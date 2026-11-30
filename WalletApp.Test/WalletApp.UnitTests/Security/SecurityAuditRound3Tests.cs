using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using WalletApp.API.Controllers;
using WalletApp.API.Extensions;
using WalletApp.API.Middleware;
using WalletApp.Application.Auth.Commands.AcceptTerms;
using WalletApp.Application.Auth.Commands.CompleteSignup;
using WalletApp.Application.Auth.Commands.Register;
using WalletApp.Application.Auth.Commands.SignupPhone;
using WalletApp.Application.Auth.Commands.VerifyLogin2fa;
using WalletApp.Application.Common.Options;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Application.Remittance.Commands.SendRemittance;
using WalletApp.Application.Services;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using WalletApp.Domain.Primitives;
using WalletApp.Infrastructure.Blockchain;
using WalletApp.Infrastructure.External.PayPal;
using WalletApp.Infrastructure.External.Swapped;
using WalletApp.Infrastructure.Security.Services;
using Xunit;

namespace WalletApp.UnitTests.Security;

public sealed class SecurityAuditRound3Tests
{
    [Fact]
    public async Task SECR3_01_CompleteSignup_And_AcceptTerms_BlockSuspendedUserTakeoverWithoutSession()
    {
        var suspendedVictim = new User
        {
            Email = "suspended@example.com",
            FullName = "Suspended Victim",
            AccountStatus = "SUSPENDED",
            IsActive = false,
            EmailVerified = true,
            PhoneVerified = true,
            TermsAccepted = true,
            WalletActivated = true
        };

        var userRepo = new Mock<IUserRepository>();
        userRepo.Setup(r => r.GetByEmailAsync(suspendedVictim.Email)).ReturnsAsync(suspendedVictim);

        var activationService = new AccountActivationService(Options.Create(new SignupOptions()));
        var tokenService = new Mock<ITokenService>();

        var completeHandler = new CompleteSignupCommandHandler(
            userRepo.Object,
            Mock.Of<ISignupSessionRepository>(),
            Mock.Of<IUserSessionRepository>(),
            tokenService.Object,
            Mock.Of<IWalletService>(),
            activationService,
            Mock.Of<IEmailSender>(),
            Mock.Of<IAuditLogRepository>(),
            Mock.Of<IUnitOfWork>(),
            Mock.Of<ILogger<CompleteSignupCommandHandler>>());

        var completeRes = await completeHandler.Handle(
            new CompleteSignupCommand(null, suspendedVictim.Email, "1.2.3.4"),
            CancellationToken.None);

        completeRes.IsFailure.Should().BeTrue();
        suspendedVictim.IsActive.Should().BeFalse();
        tokenService.Verify(t => t.GenerateAccessToken(It.IsAny<User>()), Times.Never);

        var acceptHandler = new AcceptTermsCommandHandler(
            userRepo.Object,
            Mock.Of<ISignupSessionRepository>(),
            activationService,
            Mock.Of<IAuditLogRepository>(),
            Mock.Of<IUnitOfWork>(),
            Mock.Of<ILogger<AcceptTermsCommandHandler>>());

        var acceptRes = await acceptHandler.Handle(
            new AcceptTermsCommand(null, suspendedVictim.Email, "1.0", "1.0", "1.2.3.4"),
            CancellationToken.None);

        acceptRes.IsFailure.Should().BeTrue();
        suspendedVictim.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task SECR3_02_VerifyLogin2fa_BlocksSuspendedOrInactiveUser()
    {
        var suspendedUser = new User
        {
            Email = "totp-suspended@example.com",
            PasswordHash = "hash",
            PasswordSalt = new byte[] { 1, 2, 3, 4 },
            TotpEnabled = true,
            TotpSecret = "JBSWY3DPEHPK3PXP",
            IsActive = false,
            AccountStatus = "SUSPENDED"
        };

        var userRepo = new Mock<IUserRepository>();
        userRepo.Setup(r => r.GetByEmailAsync(suspendedUser.Email)).ReturnsAsync(suspendedUser);

        var argon2 = new Mock<IArgon2Service>();
        argon2.Setup(a => a.VerifyPassword("ValidPass1!", "hash", suspendedUser.PasswordSalt)).Returns(true);

        var totp = new Mock<ITotpService>();
        totp.Setup(t => t.VerifyCode("JBSWY3DPEHPK3PXP", "123456")).Returns(true);

        var tokenService = new Mock<ITokenService>();

        var handler = new VerifyLogin2faCommandHandler(
            userRepo.Object,
            Mock.Of<IUserSessionRepository>(),
            argon2.Object,
            tokenService.Object,
            totp.Object,
            Mock.Of<ICacheService>(),
            Mock.Of<IUnitOfWork>());

        var result = await handler.Handle(
            new VerifyLogin2faCommand(suspendedUser.Email, "ValidPass1!", "123456"),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        tokenService.Verify(t => t.GenerateAccessToken(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task SECR3_03_IdempotencyMiddleware_NeverPersistsMnemonicExportOr4xxResponses()
    {
        var store = new Mock<IIdempotencyStore>();

        var mnemonicMiddleware = new IdempotencyMiddleware(
            async ctx =>
            {
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "application/json";
                await ctx.Response.WriteAsync("{\"mnemonic\":\"abandon abandon abandon abandon abandon abandon abandon abandon abandon abandon abandon about\"}");
            },
            Mock.Of<ILogger<IdempotencyMiddleware>>());

        var services = new ServiceCollection()
            .AddSingleton(store.Object)
            .BuildServiceProvider();

        var mnemonicCtx = new DefaultHttpContext { RequestServices = services };
        mnemonicCtx.Request.Method = HttpMethods.Post;
        mnemonicCtx.Request.Path = "/api/v1/wallet/mnemonic/export";
        mnemonicCtx.Request.Headers["Idempotency-Key"] = "seed-key-1";
        mnemonicCtx.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", Guid.NewGuid().ToString()) }, "jwt"));
        mnemonicCtx.Response.Body = new MemoryStream();

        await mnemonicMiddleware.InvokeAsync(mnemonicCtx);

        store.Verify(
            s => s.TrySaveAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);

        // Also ensure 400 Bad Request responses (e.g. OTP typo) are NOT persisted permanently
        var badReqMiddleware = new IdempotencyMiddleware(
            async ctx =>
            {
                ctx.Response.StatusCode = 400;
                await ctx.Response.WriteAsync("{\"success\":false}");
            },
            Mock.Of<ILogger<IdempotencyMiddleware>>());

        var sendCtx = new DefaultHttpContext { RequestServices = services };
        sendCtx.Request.Method = HttpMethods.Post;
        sendCtx.Request.Path = "/api/v1/wallet/send";
        sendCtx.Request.Headers["Idempotency-Key"] = "send-key-1";
        sendCtx.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", Guid.NewGuid().ToString()) }, "jwt"));
        sendCtx.Response.Body = new MemoryStream();

        await badReqMiddleware.InvokeAsync(sendCtx);

        store.Verify(
            s => s.TrySaveAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task SECR3_04_RegisterValidator_RejectsReservedInternalDomain_AndSignupPhoneBlocksDuplicateEmail()
    {
        var validator = new RegisterUserCommandValidator();
        var valRes = validator.Validate(new RegisterUserCommand(
            "spoof@walletapp.internal",
            "StrongPass1!",
            "Spoofer",
            null));
        valRes.IsValid.Should().BeFalse();

        var userRepo = new Mock<IUserRepository>();
        userRepo.Setup(r => r.GetByPhoneAsync("+18095557777")).ReturnsAsync((User?)null);
        userRepo.Setup(r => r.GetByEmailAsync("taken@example.com")).ReturnsAsync(new User { Email = "taken@example.com", IsActive = true });

        var phoneHandler = new SignupPhoneCommandHandler(
            userRepo.Object,
            Mock.Of<ISignupSessionRepository>(),
            Mock.Of<IArgon2Service>(),
            Mock.Of<IOtpService>(),
            Mock.Of<IOtpNotificationService>(),
            new AccountActivationService(Options.Create(new SignupOptions())),
            Mock.Of<IAuditLogRepository>(),
            Mock.Of<IUnitOfWork>(),
            Mock.Of<ILogger<SignupPhoneCommandHandler>>());

        var phoneRes = await phoneHandler.Handle(
            new SignupPhoneCommand("+18095557777", "Attacker", "taken@example.com", "1.2.3.4"),
            CancellationToken.None);

        phoneRes.IsFailure.Should().BeTrue();
        userRepo.Verify(r => r.AddAsync(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task SECR3_05_SwappedService_RejectsExternalPhishingRedirect_AndIgnoresClientZeroMarkup_AndDoesNotCreditBroadcasted()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Swapped:ApiKey"] = "pk_live_real_key_123456",
                ["Swapped:SecretKey"] = "sk_live_real_secret_123456",
                ["Swapped:WidgetBaseUrl"] = "https://widget.swapped.com",
                ["AllowedOrigins:0"] = "https://app.walletapp.com"
            })
            .Build();

        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetByUserIdAsync(It.IsAny<Guid>())).ReturnsAsync(new List<Wallet>());

        var sut = new SwappedService(config, new HttpClient(), walletRepo.Object, Mock.Of<ILogger<SwappedService>>());

        Func<Task> phishingAct = () => sut.GetOnrampWidgetUrlAsync(Guid.NewGuid(), "u@example.com", new SwappedGetWidgetUrlRequest
        {
            CurrencyCode = "ETH",
            RedirectUrl = "https://evil-phishing.org/steal"
        });
        await phishingAct.Should().ThrowAsync<ArgumentException>();

        var validUrl = await sut.GetOnrampWidgetUrlAsync(Guid.NewGuid(), "u@example.com", new SwappedGetWidgetUrlRequest
        {
            CurrencyCode = "ETH",
            Markup = 0m
        });
        validUrl.Url.Should().NotContain("markup=0");

        var userId = Guid.NewGuid();
        var broadcastJson = $$"""
        {
          "order_id": "ord-unconfirmed-1",
          "order_status": "order_broadcasted",
          "external_customer_id": "{{userId}}",
          "order_amount_usd": 50.00
        }
        """;
        using var hmac = new System.Security.Cryptography.HMACSHA256(Encoding.UTF8.GetBytes("sk_live_real_secret_123456"));
        var sig = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(broadcastJson)));

        var webhookRes = await sut.ProcessWebhookAsync(broadcastJson, sig);
        webhookRes!.Action.Should().Be(SwappedLedgerAction.None);
    }

    [Fact]
    public async Task SECR3_05_ReadRawBodyAsync_RejectsOversizedWebhookPayload()
    {
        var ctx = new DefaultHttpContext();
        var hugeBytes = new byte[300 * 1024]; // 300 KB > 256 KB limit
        ctx.Request.Body = new MemoryStream(hugeBytes);

        Func<Task> act = () => ctx.Request.ReadRawBodyAsync();
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task SECR3_07_AdminService_RejectsArbitraryKycStatus_AndClampsExcessiveLockDuration()
    {
        var user = new User { Email = "u@example.com", KycStatus = "PENDING", IsActive = true };
        var userRepo = new Mock<IUserRepository>();
        userRepo.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);

        var admin = new AdminService(userRepo.Object, Mock.Of<IAuditLogRepository>(), Mock.Of<IUnitOfWork>());

        Func<Task> badKyc = () => admin.UpdateKycStatusAsync(user.Id, new UpdateKycStatusRequest("HACKED_STATUS"));
        await badKyc.Should().ThrowAsync<ArgumentException>();

        // int.MaxValue minutes previously threw ArgumentOutOfRangeException on DateTime.UtcNow.AddMinutes
        var lockOk = await admin.LockUserAsync(user.Id, new LockUserRequest(true, int.MaxValue));
        lockOk.Should().BeTrue();
        user.LockedUntil.Should().BeBefore(DateTime.UtcNow.AddYears(2));
    }

    [Fact]
    public async Task BUGR3_01_PayPalRefundWebhook_ResolvesUserViaCaptureId_AndRecordCaptureFailedPreservesCompleted()
    {
        var userId = Guid.NewGuid();
        const string refundWithoutCustomIdJson = """
        {
          "event_type": "PAYMENT.CAPTURE.REFUNDED",
          "resource": {
            "id": "REF-DASH-1",
            "amount": { "value": "35.00", "currency_code": "USD" },
            "links": [
              { "href": "https://api.paypal.com/v2/payments/captures/CAP-ORIG-77", "rel": "up", "method": "GET" }
            ]
          }
        }
        """;

        var payPalSvc = new Mock<IPayPalService>();
        payPalSvc.Setup(p => p.VerifyWebhookSignatureAsync(It.IsAny<PayPalWebhookHeaders>(), refundWithoutCustomIdJson))
            .ReturnsAsync(true);

        var realParser = new PayPalService(
            new HttpClient(),
            new ConfigurationBuilder().Build(),
            new MemoryCache(new MemoryCacheOptions()),
            Mock.Of<ILogger<PayPalService>>());

        var parsed = realParser.ParsePaymentEvent(refundWithoutCustomIdJson);
        parsed.Should().NotBeNull();
        parsed!.Action.Should().Be(PayPalLedgerAction.Debit);

        payPalSvc.Setup(p => p.ParsePaymentEvent(refundWithoutCustomIdJson)).Returns(parsed);

        var paymentRepo = new Mock<IPaymentRepository>();
        var completedOrder = new Payment
        {
            UserId = userId,
            Provider = "PayPal",
            OrderId = "ORD-77",
            CaptureId = "CAP-ORIG-77",
            Amount = 35m,
            Currency = "USD",
            Status = PaymentStatus.Completed
        };
        paymentRepo.Setup(r => r.GetByOrderIdAsync("ORD-77")).ReturnsAsync(completedOrder);
        paymentRepo.Setup(r => r.FindAsync(It.IsAny<System.Linq.Expressions.Expression<Func<Payment, bool>>>()))
            .ReturnsAsync(new List<Payment> { completedOrder });

        var paymentService = new PaymentService(paymentRepo.Object);

        // Ensure RecordCaptureFailedAsync NEVER clobbers an already-Completed order
        await paymentService.RecordCaptureFailedAsync("ORD-77", "ORDER_ALREADY_CAPTURED");
        completedOrder.Status.Should().Be(PaymentStatus.Completed);

        var ledger = new Mock<ILedgerService>();
        ledger.Setup(l => l.DebitAsync(userId, "USD", 35m, "PAYPAL_REFUND", "REF-DASH-1", It.IsAny<string>()))
            .ReturnsAsync(true);

        var controller = new PayPalController(payPalSvc.Object, ledger.Object, paymentService)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        controller.HttpContext.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(refundWithoutCustomIdJson));

        var resp = await controller.PayPalWebhook();
        resp.Should().BeOfType<OkResult>();
        ledger.Verify(l => l.DebitAsync(userId, "USD", 35m, "PAYPAL_REFUND", "REF-DASH-1", It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public void BUGR3_02_SendRemittanceValidator_RejectsNegativeAmountAndInvalidPhone()
    {
        var validatorType = typeof(SendRemittanceCommand).Assembly
            .GetType("WalletApp.Application.Remittance.Commands.SendRemittance.SendRemittanceCommandValidator");
        validatorType.Should().NotBeNull("SendRemittanceCommand must have a FluentValidation validator");

        var validator = (FluentValidation.IValidator<SendRemittanceCommand>)Activator.CreateInstance(validatorType!)!;
        var res = validator.Validate(new SendRemittanceCommand(
            Guid.NewGuid(),
            new RemittanceRequest(Guid.NewGuid(), "not-a-phone", -100m, "12")));

        res.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task BUGR3_03_TransactionConfirmationProcessor_ConfirmsMinedTxEvenWhenOlderThanTimeout()
    {
        var solanaMock = new Mock<ISolanaBlockchainService>();
        var ethMock = new Mock<IEthereumBlockchainService>();
        var btcMock = new Mock<IBitcoinBlockchainService>();
        var txRepoMock = new Mock<ITransactionRepository>();
        var uowMock = new Mock<IUnitOfWork>();

        var tx = new Transaction
        {
            BlockchainNetwork = "BTC_MAINNET",
            BlockchainTxHash = "mined_during_downtime_hash",
            Status = TransactionStatus.Pending,
            Confirmations = 0,
            RequiredConfirmations = 3
        };

        var field = typeof(AuditableEntity).GetField("<CreatedAt>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance);
        field?.SetValue(tx, DateTime.UtcNow.AddHours(-5));

        btcMock.Setup(b => b.GetTransactionConfirmationsAsync("mined_during_downtime_hash"))
            .ReturnsAsync((4, true, false));

        txRepoMock.Setup(r => r.GetPendingTransactionsAsync()).ReturnsAsync(new List<Transaction> { tx });

        var services = new ServiceCollection()
            .AddSingleton(solanaMock.Object)
            .AddSingleton(ethMock.Object)
            .AddSingleton(btcMock.Object)
            .AddSingleton(txRepoMock.Object)
            .AddSingleton(uowMock.Object)
            .BuildServiceProvider();

        var scopeMock = new Mock<IServiceScope>();
        scopeMock.Setup(s => s.ServiceProvider).Returns(services);
        var scopeFactoryMock = new Mock<IServiceScopeFactory>();
        scopeFactoryMock.Setup(f => f.CreateScope()).Returns(scopeMock.Object);

        var processor = new TransactionConfirmationProcessor(scopeFactoryMock.Object, Mock.Of<ILogger<TransactionConfirmationProcessor>>());
        var method = typeof(TransactionConfirmationProcessor)
            .GetMethod("ProcessPendingTransactionsAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;

        await (Task)method.Invoke(processor, new object[] { CancellationToken.None })!;

        tx.Status.Should().Be(TransactionStatus.Confirmed);
    }

    [Fact]
    public async Task BUGR3_04_OtpService_EmailAndActivationOtps_UseFiveMinuteExpiryMatchingNotificationCopy()
    {
        OtpCode? savedOtp = null;
        var repo = new Mock<IOtpCodeRepository>();
        repo.Setup(r => r.AddAsync(It.IsAny<OtpCode>()))
            .Callback<OtpCode>(o => savedOtp = o)
            .Returns(Task.CompletedTask);

        var sut = new OtpService(repo.Object);
        await sut.GenerateOtpAsync(Guid.NewGuid(), OtpPurpose.AccountActivation);

        savedOtp.Should().NotBeNull();
        savedOtp!.ExpiresAt.Should().BeAfter(DateTime.UtcNow.AddMinutes(4));
    }

    [Fact]
    public async Task SECR3_04B_RegisterThenActivate_ClosesSignupSession_AndSignupPhoneDetachesUnverifiedSquattedPhone()
    {
        User? registeredUser = null;
        SignupSession? createdSession = null;

        var userRepo = new Mock<IUserRepository>();
        userRepo.Setup(r => r.GetByEmailAsync("newuser@example.com")).ReturnsAsync(() => registeredUser);
        userRepo.Setup(r => r.AddAsync(It.IsAny<User>()))
            .Callback<User>(u => registeredUser = u)
            .Returns(Task.CompletedTask);

        var signupSessionRepo = new Mock<ISignupSessionRepository>();
        signupSessionRepo.Setup(r => r.AddAsync(It.IsAny<SignupSession>()))
            .Callback<SignupSession>(s => createdSession = s)
            .Returns(Task.CompletedTask);
        signupSessionRepo.Setup(r => r.GetActiveByUserIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(() => createdSession is { IsCompleted: false } ? createdSession : null);

        var otpSvc = new Mock<IOtpService>();
        otpSvc.Setup(o => o.GenerateOtpAsync(It.IsAny<Guid>(), OtpPurpose.AccountActivation, It.IsAny<string?>()))
            .ReturnsAsync("654321");
        otpSvc.Setup(o => o.VerifyOtpAsync(It.IsAny<Guid>(), OtpPurpose.AccountActivation, "654321"))
            .ReturnsAsync(true);

        var tokenSvc = new Mock<ITokenService>();
        tokenSvc.Setup(t => t.GenerateAccessToken(It.IsAny<User>())).Returns("activated_jwt");
        tokenSvc.Setup(t => t.GenerateRefreshToken()).Returns("activated_rt");

        var walletSvc = new Mock<IWalletService>();
        walletSvc.Setup(w => w.CreateHdWalletsForUserAsync(It.IsAny<User>()))
            .ReturnsAsync(new List<Wallet>());

        var argon2 = new Mock<IArgon2Service>();
        argon2.Setup(a => a.HashPassword(It.IsAny<string>(), It.IsAny<byte[]>())).Returns("hash");

        var regHandler = new RegisterUserCommandHandler(
            userRepo.Object,
            Mock.Of<IUserSessionRepository>(),
            argon2.Object,
            tokenSvc.Object,
            walletSvc.Object,
            Mock.Of<IUnitOfWork>(),
            Options.Create(new SignupOptions { RequireEmailVerification = true }),
            otpSvc.Object,
            Mock.Of<IOtpNotificationService>(),
            signupSessionRepo.Object);

        var regResult = await regHandler.Handle(
            new RegisterUserCommand("newuser@example.com", "Test@Password1!", "New User", null),
            CancellationToken.None);

        regResult.IsSuccess.Should().BeTrue();
        regResult.Value.OnboardingRequired.Should().BeTrue();
        regResult.Value.AccessToken.Should().BeNull();
        createdSession.Should().NotBeNull();
        createdSession!.IsCompleted.Should().BeFalse();

        var activateCtor = typeof(WalletApp.Application.Auth.Commands.Activate.ActivateAccountCommandHandler)
            .GetConstructors()[0];
        var activateParams = activateCtor.GetParameters();
        var activateArgs = new object?[activateParams.Length];
        activateArgs[0] = userRepo.Object;
        activateArgs[1] = Mock.Of<IUserSessionRepository>();
        activateArgs[2] = otpSvc.Object;
        activateArgs[3] = tokenSvc.Object;
        activateArgs[4] = walletSvc.Object;
        activateArgs[5] = Mock.Of<IUnitOfWork>();
        if (activateParams.Length > 6)
            activateArgs[6] = signupSessionRepo.Object;

        var activateHandler = (WalletApp.Application.Auth.Commands.Activate.ActivateAccountCommandHandler)activateCtor.Invoke(activateArgs);
        var actResult = await activateHandler.Handle(
            new WalletApp.Application.Auth.Commands.Activate.ActivateAccountCommand("newuser@example.com", "654321"),
            CancellationToken.None);

        actResult.IsSuccess.Should().BeTrue();
        actResult.Value.AccessToken.Should().Be("activated_jwt");
        createdSession.IsCompleted.Should().BeTrue("activating via OTP must close the pending SignupSession");

        // Also ensure an unactivated email squatter cannot hijack a real phone owner's SignupPhone flow
        var squatter = new User
        {
            Email = "squatter@example.com",
            Phone = "+18095559876",
            PhoneVerified = false,
            PasswordHash = "argon2$hash",
            IsActive = false,
            AccountStatus = "PENDING_VERIFICATION"
        };
        User? newlyCreatedPhoneUser = null;
        var phoneUserRepo = new Mock<IUserRepository>();
        phoneUserRepo.Setup(r => r.GetByPhoneAsync("+18095559876")).ReturnsAsync(squatter);
        phoneUserRepo.Setup(r => r.AddAsync(It.IsAny<User>()))
            .Callback<User>(u => newlyCreatedPhoneUser = u)
            .Returns(Task.CompletedTask);

        var phoneOtpSvc = new Mock<IOtpService>();
        phoneOtpSvc.Setup(o => o.GenerateOtpAsync(It.IsAny<Guid>(), OtpPurpose.PhoneVerification, It.IsAny<string?>()))
            .ReturnsAsync("112233");

        var phoneHandler = new SignupPhoneCommandHandler(
            phoneUserRepo.Object,
            Mock.Of<ISignupSessionRepository>(),
            Mock.Of<IArgon2Service>(),
            phoneOtpSvc.Object,
            Mock.Of<IOtpNotificationService>(),
            new AccountActivationService(Options.Create(new SignupOptions())),
            Mock.Of<IAuditLogRepository>(),
            Mock.Of<IUnitOfWork>(),
            Mock.Of<ILogger<SignupPhoneCommandHandler>>());

        var phoneResult = await phoneHandler.Handle(
            new SignupPhoneCommand("+18095559876", "Real Owner", null, "127.0.0.1"),
            CancellationToken.None);

        phoneResult.IsSuccess.Should().BeTrue();
        squatter.Phone.Should().BeEmpty("unverified squatted phone on unactivated password account must be detached");
        newlyCreatedPhoneUser.Should().NotBeNull("legitimate phone owner must get a fresh phone account, not the squatter's account");
        phoneResult.Value.UserId.Should().Be(newlyCreatedPhoneUser!.Id);
    }
}
