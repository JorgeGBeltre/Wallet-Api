using System;
using System.Collections.Generic;
using System.IO;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using WalletApp.API.Controllers;
using WalletApp.API.Middleware;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Application.Services;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using Xunit;

namespace WalletApp.UnitTests.Security;

public sealed class SecurityAuditPhase2Tests
{
    [Fact]
    public async Task SEC06_IdempotencyMiddleware_SkipsAnonymousAuthRoute_AndNeverStoresAuthTokens()
    {
        var storeMock = new Mock<IIdempotencyStore>();
        var services = new ServiceCollection()
            .AddSingleton(storeMock.Object)
            .BuildServiceProvider();

        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/api/v1/auth/login";
        context.Request.Headers["Idempotency-Key"] = "anon-key-1";
        context.Response.Body = new MemoryStream();

        bool nextCalled = false;
        var middleware = new IdempotencyMiddleware(
            async ctx =>
            {
                nextCalled = true;
                ctx.Response.StatusCode = 200;
                await ctx.Response.WriteAsync("{\"accessToken\":\"secret-jwt\"}");
            },
            Mock.Of<ILogger<IdempotencyMiddleware>>());

        await middleware.InvokeAsync(context);

        nextCalled.Should().BeTrue();
        storeMock.Verify(
            s => s.TrySaveAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task SEC06_IdempotencyMiddleware_RejectsOversizedKeyBeforeExecutingNext()
    {
        var storeMock = new Mock<IIdempotencyStore>();
        var services = new ServiceCollection()
            .AddSingleton(storeMock.Object)
            .BuildServiceProvider();

        var context = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", Guid.NewGuid().ToString()) }, "jwt"))
        };
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/api/v1/payments";
        context.Request.Headers["Idempotency-Key"] = new string('k', 200);
        context.Response.Body = new MemoryStream();

        bool nextCalled = false;
        var middleware = new IdempotencyMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            Mock.Of<ILogger<IdempotencyMiddleware>>());

        await middleware.InvokeAsync(context);

        nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task SEC07_SwappedController_GetOrderStatus_ForbidsCrossUserOrderAccess()
    {
        var callerId = Guid.NewGuid();
        var victimId = Guid.NewGuid();

        var swappedService = new Mock<ISwappedService>();
        swappedService.Setup(s => s.GetOrderStatusAsync("ord-victim"))
            .ReturnsAsync(new SwappedOrderStatusResponse
            {
                Success = true,
                Data = new SwappedOrderStatusData
                {
                    OrderId = "ord-victim",
                    ExternalCustomerId = victimId.ToString(),
                    OrderCryptoAddress = "0xVictimWallet"
                }
            });

        var controller = new SwappedController(
            swappedService.Object,
            Mock.Of<ILedgerService>(),
            Mock.Of<IPaymentService>())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", callerId.ToString()) }, "jwt"))
                }
            }
        };

        var actionResult = await controller.GetOrderStatus(new SwappedOrderStatusRequest { OrderId = "ord-victim" });

        actionResult.Should().BeOfType<ForbidResult>();
    }

    [Fact]
    public async Task SEC08_AmlService_ExcludesFailedTransactionsFromDailyLimit()
    {
        var user = new User { KycStatus = "APPROVED" };
        var wallet = new Wallet { UserId = user.Id };

        var userRepo = new Mock<IUserRepository>();
        var walletRepo = new Mock<IWalletRepository>();
        var txRepo = new Mock<ITransactionRepository>();
        var oracle = new Mock<IPriceOracle>();

        userRepo.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        walletRepo.Setup(r => r.GetByUserIdAsync(user.Id)).ReturnsAsync(new List<Wallet> { wallet });
        oracle.Setup(o => o.GetUsdPricesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, decimal> { ["BTC"] = 90000m, ["USDC"] = 1m });

        var failedPastTx = new Transaction
        {
            FromWalletId = wallet.Id,
            Amount = 3.0m, // $270k if counted, but Failed on-chain
            BlockchainNetwork = "BTC_MAINNET",
            Status = TransactionStatus.Failed,
            CreatedAt = DateTime.UtcNow.AddHours(-1)
        };

        txRepo.Setup(r => r.FindAsync(It.IsAny<Expression<Func<Transaction, bool>>>()))
            .ReturnsAsync((Expression<Func<Transaction, bool>> pred) =>
                new[] { failedPastTx }.Where(pred.Compile()).ToList());

        var sut = new AmlService(userRepo.Object, walletRepo.Object, txRepo.Object, oracle.Object);

        var result = await sut.ValidateTransactionAsync(user.Id, 500m, "USDC");

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task BUG01_CardService_DeleteCard_ScrubsCardTokenAndPromotesNextActiveCard()
    {
        var userId = Guid.NewGuid();
        var defaultCard = new Card
        {
            UserId = userId,
            CardToken = "pm_reuse_123",
            IsActive = true,
            IsDefault = true
        };
        var backupCard = new Card
        {
            UserId = userId,
            CardToken = "pm_backup_456",
            IsActive = true,
            IsDefault = false
        };

        var cardRepo = new Mock<ICardRepository>();
        var uow = new Mock<IUnitOfWork>();
        cardRepo.Setup(r => r.GetByIdAsync(defaultCard.Id)).ReturnsAsync(defaultCard);
        cardRepo.Setup(r => r.GetByUserIdAsync(userId)).ReturnsAsync(new List<Card> { backupCard });

        var sut = new CardService(cardRepo.Object, uow.Object);
        var deleted = await sut.DeleteCardAsync(userId, defaultCard.Id);

        deleted.Should().BeTrue();
        defaultCard.IsActive.Should().BeFalse();
        defaultCard.IsDefault.Should().BeFalse();
        defaultCard.CardToken.Should().StartWith("del_");
        backupCard.IsDefault.Should().BeTrue();
    }

    [Fact]
    public async Task BUG04_LedgerService_NormalizesCurrencyToUppercase()
    {
        var userId = Guid.NewGuid();
        LedgerEntry? saved = null;

        var repo = new Mock<ILedgerRepository>();
        repo.Setup(r => r.ExistsByReferenceAsync("ref-1")).ReturnsAsync(false);
        repo.Setup(r => r.AddAsync(It.IsAny<LedgerEntry>()))
            .Callback<LedgerEntry>(e => saved = e)
            .Returns(Task.CompletedTask);

        var sut = new LedgerService(repo.Object);
        var ok = await sut.CreditAsync(userId, " usd ", 50m, "STRIPE_TOPUP", "ref-1");

        ok.Should().BeTrue();
        saved.Should().NotBeNull();
        saved!.Currency.Should().Be("USD");
    }

    [Fact]
    public async Task BUG04_RemittanceService_ProcessMonCashWebhook_RejectsJsonKeySubstringMatch()
    {
        var tx = new Transaction
        {
            FromWalletId = Guid.NewGuid(),
            ToAddress = "+50912345678",
            Amount = 50m,
            Status = TransactionStatus.Pending,
            MonCashReference = "mc-tok-1",
            MonCashStatus = "PENDING",
            Metadata = """{"destination_phone":"+50912345678","order_id":"REMIT_REAL999","fees_usdc":1.5}"""
        };

        var txRepo = new Mock<ITransactionRepository>();
        txRepo.Setup(r => r.FindAsync(It.IsAny<Expression<Func<Transaction, bool>>>()))
            .ReturnsAsync(new List<Transaction> { tx });

        var sut = new RemittanceService(
            Mock.Of<IWalletRepository>(),
            txRepo.Object,
            Mock.Of<IOtpService>(),
            Mock.Of<IMonCashClient>(),
            new ConfigurationBuilder().Build(),
            Mock.Of<IAmlService>(),
            Mock.Of<IAuditLogRepository>(),
            Mock.Of<IUnitOfWork>());

        var matched = await sut.ProcessMonCashWebhookAsync("destination_phone", "txn-1", "successful");

        matched.Should().BeFalse();
        tx.MonCashStatus.Should().Be("PENDING");
    }

    [Fact]
    public async Task SEC06_IdempotencyMiddleware_Returns422_WhenKeyReusedWithDifferentPayload()
    {
        var userId = Guid.NewGuid();
        var storeMock = new Mock<IIdempotencyStore>();
        storeMock.Setup(s => s.TryGetAsync($"{userId}:idem-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new IdempotentResponse(200, "application/json", "{\"ok\":true}", "POST /api/v1/wallet/send#deadbeef"));

        var services = new ServiceCollection()
            .AddSingleton(storeMock.Object)
            .BuildServiceProvider();

        var context = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", userId.ToString()) }, "jwt"))
        };
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/api/v1/wallet/send";
        context.Request.Headers["Idempotency-Key"] = "idem-1";
        context.Request.Body = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("{\"amount\":999}"));
        context.Response.Body = new MemoryStream();

        var middleware = new IdempotencyMiddleware(_ => Task.CompletedTask, Mock.Of<ILogger<IdempotencyMiddleware>>());
        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status422UnprocessableEntity);
    }

    [Fact]
    public async Task SEC08_Disable2fa_DecryptsEncryptedSecret_PreventsReplay_AndLogsAudit()
    {
        var user = new User
        {
            Email = "2fa@example.com",
            TotpEnabled = true,
            TotpSecret = "enc:CIPHER_SECRET"
        };

        var userRepo = new Mock<IUserRepository>();
        var totp = new Mock<ITotpService>();
        var uow = new Mock<IUnitOfWork>();
        var kv = new Mock<IKeyVaultService>();
        var cache = new Mock<ICacheService>();
        var audit = new Mock<IAuditLogRepository>();

        userRepo.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        kv.Setup(k => k.DecryptPrivateKeyAsync("CIPHER_SECRET"))
            .ReturnsAsync(System.Text.Encoding.UTF8.GetBytes("JBSWY3DPEHPK3PXP"));
        totp.Setup(t => t.VerifyCode("JBSWY3DPEHPK3PXP", "123456")).Returns(true);

        bool alreadyUsed = false;
        cache.Setup(c => c.GetAsync<bool>($"totp_used:{user.Id}:123456", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => alreadyUsed);
        cache.Setup(c => c.SetAsync($"totp_used:{user.Id}:123456", true, It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .Callback(() => alreadyUsed = true)
            .Returns(Task.CompletedTask);

        // Use reflection/Activator so the test compiles even before optional constructor params are wired
        var handlerType = typeof(WalletApp.Application.Auth.Commands.TwoFactor.Disable.Disable2faCommand).Assembly
            .GetType("WalletApp.Application.Auth.Commands.TwoFactor.Disable.Disable2faCommandHandler")!;
        var ctor = handlerType.GetConstructors()[0];
        var ctorParams = ctor.GetParameters();
        var args = new object?[ctorParams.Length];
        args[0] = userRepo.Object;
        args[1] = totp.Object;
        args[2] = uow.Object;
        for (int i = 3; i < ctorParams.Length; i++)
        {
            if (ctorParams[i].ParameterType == typeof(IKeyVaultService)) args[i] = kv.Object;
            else if (ctorParams[i].ParameterType == typeof(ICacheService)) args[i] = cache.Object;
            else if (ctorParams[i].ParameterType == typeof(IAuditLogRepository)) args[i] = audit.Object;
        }

        dynamic sut = ctor.Invoke(args);
        WalletApp.Shared.Result<TwoFactorStatusResponse> result = await sut.Handle(
            new WalletApp.Application.Auth.Commands.TwoFactor.Disable.Disable2faCommand(user.Id, "123456"),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        audit.Verify(a => a.AddAsync(It.Is<AuditLog>(l => l.Action.Contains("2FA") || l.Action.Contains("TWO_FACTOR"))), Times.Once);
    }

    [Fact]
    public async Task BUG02_DeleteAccount_AllowsVerifiedAccountDeletionOtp_ForLegacyPhoneOrGoogleUser_AndScrubsWalletsAndPaymentMethods()
    {
        var user = new User
        {
            Email = "phone_123@walletapp.internal",
            Phone = "+18095550101",
            PasswordHash = "legacy-random-hash-unknown-to-user",
            PasswordSalt = new byte[] { 1, 2, 3, 4 },
            IsActive = true
        };
        var wallet = new Wallet
        {
            UserId = user.Id,
            EncryptedPrivateKey = "enc_priv_key_material",
            IsPrimary = true
        };
        user.Wallets.Add(wallet);

        var pm = new PaymentMethod
        {
            UserId = user.Id,
            PaymentToken = "nfc_tok_123",
            IsActive = true,
            IsDefault = true
        };

        var userRepo = new Mock<IUserRepository>();
        var sessionRepo = new Mock<IUserSessionRepository>();
        var cardRepo = new Mock<ICardRepository>();
        var pmRepo = new Mock<IPaymentMethodRepository>();
        var walletRepo = new Mock<IWalletRepository>();
        var argon2 = new Mock<IArgon2Service>();
        var blacklist = new Mock<ITokenBlacklist>();
        var audit = new Mock<IAuditLogRepository>();
        var otp = new Mock<IOtpService>();
        var uow = new Mock<IUnitOfWork>();

        userRepo.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        sessionRepo.Setup(r => r.FindAsync(It.IsAny<Expression<Func<UserSession, bool>>>())).ReturnsAsync(new List<UserSession>());
        cardRepo.Setup(r => r.FindAsync(It.IsAny<Expression<Func<Card, bool>>>())).ReturnsAsync(new List<Card>());
        pmRepo.Setup(r => r.FindAsync(It.IsAny<Expression<Func<PaymentMethod, bool>>>())).ReturnsAsync(new List<PaymentMethod> { pm });
        otp.Setup(o => o.VerifyOtpAsync(user.Id, OtpPurpose.AccountDeletion, "654321")).ReturnsAsync(true);

        var ctor = typeof(WalletApp.Application.Auth.Commands.DeleteAccount.DeleteAccountCommandHandler).GetConstructors()[0];
        var ctorParams = ctor.GetParameters();
        var args = new object?[ctorParams.Length];
        for (int i = 0; i < ctorParams.Length; i++)
        {
            var pt = ctorParams[i].ParameterType;
            if (pt == typeof(IUserRepository)) args[i] = userRepo.Object;
            else if (pt == typeof(IUserSessionRepository)) args[i] = sessionRepo.Object;
            else if (pt == typeof(ICardRepository)) args[i] = cardRepo.Object;
            else if (pt == typeof(IArgon2Service)) args[i] = argon2.Object;
            else if (pt == typeof(ITokenBlacklist)) args[i] = blacklist.Object;
            else if (pt == typeof(IAuditLogRepository)) args[i] = audit.Object;
            else if (pt == typeof(IUnitOfWork)) args[i] = uow.Object;
            else if (pt == typeof(IOtpService)) args[i] = otp.Object;
            else if (pt == typeof(IPaymentMethodRepository)) args[i] = pmRepo.Object;
            else if (pt == typeof(IWalletRepository)) args[i] = walletRepo.Object;
        }

        var sut = (WalletApp.Application.Auth.Commands.DeleteAccount.DeleteAccountCommandHandler)ctor.Invoke(args);
        var result = await sut.Handle(
            new WalletApp.Application.Auth.Commands.DeleteAccount.DeleteAccountCommand(
                user.Id, Password: "654321", GoogleIdToken: null, Confirmation: "ELIMINAR", IpAddress: "127.0.0.1"),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        wallet.EncryptedPrivateKey.Should().BeEmpty();
        pm.IsActive.Should().BeFalse();
        pm.PaymentToken.Should().StartWith("del_");
    }

    [Fact]
    public async Task BUG04_StripeWebhook_RefundInsufficientBalance_RecordsCriticalAuditLog()
    {
        var userId = Guid.NewGuid();
        var stripeService = new Mock<IStripeService>();
        stripeService.Setup(s => s.ProcessWebhookAsync(It.IsAny<string>(), "sig_ok"))
            .ReturnsAsync(new StripeWebhookEventResponse
            {
                Action = StripeLedgerAction.Debit,
                UserId = userId,
                Amount = 250m,
                Currency = "USD",
                Reference = "re_123",
                SessionId = "cs_123"
            });

        var ledger = new Mock<ILedgerService>();
        ledger.Setup(l => l.DebitAsync(userId, "USD", 250m, "STRIPE_REFUND", "re_123", It.IsAny<string>()))
            .ReturnsAsync(false); // Insufficient balance!

        var audit = new Mock<IAuditLogRepository>();
        var uow = new Mock<IUnitOfWork>();

        var services = new ServiceCollection()
            .AddSingleton(audit.Object)
            .AddSingleton(uow.Object)
            .BuildServiceProvider();

        var controller = new StripeController(
            stripeService.Object,
            ledger.Object,
            Mock.Of<IPaymentService>())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { RequestServices = services }
            }
        };
        controller.HttpContext.Request.Headers["Stripe-Signature"] = "sig_ok";
        controller.HttpContext.Request.Body = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("{}"));

        var actionResult = await controller.StripeWebhook();

        actionResult.Should().BeOfType<OkResult>();
        audit.Verify(a => a.AddAsync(It.Is<AuditLog>(l => l.Severity == "CRITICAL" && l.UserId == userId)), Times.Once);
    }
}
