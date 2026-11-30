using System;
using System.Collections.Generic;
using System.IO;
using System.Linq.Expressions;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using WalletApp.API.Controllers;
using WalletApp.Application.Auth.Commands.ForgotPassword;
using WalletApp.Application.Auth.Commands.ResetPassword;
using WalletApp.Application.Auth.Commands.SignupEmail;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Application.PaymentMethods.Commands.DeletePaymentMethod;
using WalletApp.Application.Services;
using WalletApp.Application.Wallets.Commands.ExportMnemonic;
using WalletApp.Application.Wallets.Commands.RegisterRet;
using WalletApp.Application.Wallets.Commands.ResolveRet;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using WalletApp.Infrastructure.External.PayPal;
using WalletApp.Infrastructure.External.Stripe;
using WalletApp.Infrastructure.Redis;
using WalletApp.Infrastructure.Security;
using Xunit;

namespace WalletApp.UnitTests.Security;

public sealed class SecurityAuditRound2Tests
{
    [Fact]
    public void SECR2_01_WebhookSignatureValidator_RejectsPlaceholderChangeMeSecret()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Webhooks:Kyc:Secret"] = "CHANGE_ME_kyc_webhook_secret"
            })
            .Build();

        var validator = new WebhookSignatureValidator(config, Mock.Of<ILogger<WebhookSignatureValidator>>());
        const string payload = "{\"userId\":\"00000000-0000-0000-0000-000000000001\",\"status\":\"approved\"}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes("CHANGE_ME_kyc_webhook_secret"));
        var forgedSig = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();

        validator.IsValid("Kyc", payload, forgedSig).Should().BeFalse();
    }

    [Fact]
    public async Task SECR2_02_RetRegistry_BlocksCrossUserOverwrite_AndPreservesRetWhenSelfResolved()
    {
        var victimUser = new User { FullName = "Victim Merchant", IsActive = true };
        var victimId = victimUser.Id;
        var attackerId = Guid.NewGuid();
        var payerId = Guid.NewGuid();
        string ret = new string('a', 64);

        var registry = new InMemoryRetRegistry();
        var registerVictim = new RegisterRetCommandHandler(registry);
        var registerAttacker = new RegisterRetCommandHandler(registry);

        (await registerVictim.Handle(new RegisterRetCommand(victimId, ret), CancellationToken.None))
            .IsSuccess.Should().BeTrue();

        // Attacker tries to hijack victim's displayed QR RET
        var hijackResult = await registerAttacker.Handle(new RegisterRetCommand(attackerId, ret), CancellationToken.None);
        hijackResult.IsFailure.Should().BeTrue();

        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetPrimaryWalletAsync(victimId, "SOL_DEVNET"))
            .ReturnsAsync(new Wallet { UserId = victimId, BlockchainNetwork = "SOL_DEVNET", PublicAddress = "VictimSolAddress11111111111111111" });
        var userRepo = new Mock<IUserRepository>();
        userRepo.Setup(r => r.GetByIdAsync(victimId))
            .ReturnsAsync(victimUser);

        var resolver = new ResolveRetCommandHandler(registry, walletRepo.Object, userRepo.Object);

        // Victim accidentally scanning their own QR must NOT destroy the RET for the real payer
        var selfAttempt = await resolver.Handle(new ResolveRetCommand(victimId, ret, "SOL_DEVNET"), CancellationToken.None);
        selfAttempt.IsFailure.Should().BeTrue();

        // Real payer resolves and receives Victim's address (never Attacker's)
        var resolved = await resolver.Handle(new ResolveRetCommand(payerId, ret, "SOL_DEVNET"), CancellationToken.None);
        resolved.IsSuccess.Should().BeTrue();
        resolved.Value.ToAddress.Should().Be("VictimSolAddress11111111111111111");
    }

    [Fact]
    public async Task SECR2_03_ForgotPassword_NeverSendsSmsToUnverifiedPhone()
    {
        var user = new User
        {
            Email = "victim@example.com",
            Phone = "+18095559999",
            PhoneVerified = false,
            IsActive = true
        };

        var userRepo = new Mock<IUserRepository>();
        var otpService = new Mock<IOtpService>();
        var notifier = new Mock<IOtpNotificationService>();

        userRepo.Setup(r => r.GetByEmailAsync(user.Email)).ReturnsAsync(user);
        otpService.Setup(o => o.GenerateOtpAsync(user.Id, OtpPurpose.PasswordReset, It.IsAny<string?>()))
            .ReturnsAsync("112233");

        var handler = new ForgotPasswordCommandHandler(userRepo.Object, otpService.Object, notifier.Object);
        await handler.Handle(new ForgotPasswordCommand(user.Email), CancellationToken.None);

        notifier.Verify(
            n => n.SendOtpAsync(user.Email, null, "112233", OtpPurpose.PasswordReset),
            Times.Once);
    }

    [Fact]
    public async Task SECR2_04_SignupEmail_BlocksWrongPasswordOnPendingAccount_WithoutIssuingSessionToken()
    {
        var pendingUser = new User
        {
            Email = "pending@example.com",
            Phone = "+18095550000",
            PasswordHash = "real-hash",
            PasswordSalt = new byte[] { 1, 2, 3, 4 },
            AccountStatus = "PENDING_VERIFICATION",
            IsActive = false
        };

        var userRepo = new Mock<IUserRepository>();
        var sessionRepo = new Mock<ISignupSessionRepository>();
        var argon2 = new Mock<IArgon2Service>();

        userRepo.Setup(r => r.GetByEmailAsync("pending@example.com")).ReturnsAsync(pendingUser);
        argon2.Setup(a => a.VerifyPassword("WrongPass1!", "real-hash", pendingUser.PasswordSalt)).Returns(false);

        var sut = new SignupEmailCommandHandler(
            userRepo.Object,
            sessionRepo.Object,
            argon2.Object,
            Mock.Of<IOtpService>(),
            Mock.Of<IOtpNotificationService>(),
            Mock.Of<IAccountActivationService>(),
            Mock.Of<IAuditLogRepository>(),
            Mock.Of<IUnitOfWork>(),
            Mock.Of<ILogger<SignupEmailCommandHandler>>());

        var result = await sut.Handle(
            new SignupEmailCommand("pending@example.com", "WrongPass1!", "Attacker", null, "127.0.0.1"),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        sessionRepo.Verify(s => s.AddAsync(It.IsAny<SignupSession>()), Times.Never);
    }

    [Fact]
    public async Task SECR2_04_AdminLock_ResetsFailedAttempts_SoResetPasswordCannotClearAdminLock()
    {
        var user = new User
        {
            Email = "locked@example.com",
            FailedLoginAttempts = 2, // Historical typo before admin lock
            IsActive = true
        };

        var userRepo = new Mock<IUserRepository>();
        var sessionRepo = new Mock<IUserSessionRepository>();
        var auditRepo = new Mock<IAuditLogRepository>();
        var otp = new Mock<IOtpService>();
        var argon2 = new Mock<IArgon2Service>();
        var blacklist = new Mock<ITokenBlacklist>();
        var uow = new Mock<IUnitOfWork>();

        userRepo.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        userRepo.Setup(r => r.GetByEmailAsync(user.Email)).ReturnsAsync(user);
        sessionRepo.Setup(s => s.FindAsync(It.IsAny<Expression<Func<UserSession, bool>>>()))
            .ReturnsAsync(new List<UserSession>());
        otp.Setup(o => o.VerifyOtpAsync(user.Id, OtpPurpose.PasswordReset, "123456")).ReturnsAsync(true);
        argon2.Setup(a => a.HashPassword(It.IsAny<string>(), It.IsAny<byte[]>())).Returns("new-hash");

        var admin = new AdminService(userRepo.Object, auditRepo.Object, uow.Object, sessionRepo.Object, blacklist.Object);
        await admin.LockUserAsync(user.Id, new LockUserRequest(true, 43200));

        var reset = new ResetPasswordCommandHandler(
            userRepo.Object, sessionRepo.Object, otp.Object, argon2.Object, blacklist.Object, auditRepo.Object, uow.Object);
        await reset.Handle(new ResetPasswordCommand(user.Email, "123456", "NewStrong1!"), CancellationToken.None);

        user.IsLocked.Should().BeTrue();
    }

    [Fact]
    public async Task SECR2_06_PayPalService_RejectsExternalPhishingReturnUrl()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PayPal:IsSandbox"] = "true"
            })
            .Build();

        var sut = new PayPalService(
            new HttpClient(),
            config,
            new MemoryCache(new MemoryCacheOptions()),
            Mock.Of<ILogger<PayPalService>>());

        Func<Task> act = () => sut.CreateOrderAsync(Guid.NewGuid(), new PayPalCreateOrderRequest
        {
            Amount = 25m,
            Currency = "USD",
            ReturnUrl = "https://evil-phishing.example.org/steal",
            CancelUrl = "wandroid://paypal/cancel"
        });

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task BUGR2_01_StripeController_RefundWebhook_DebitsLedgerUsingPaymentOrder_WhenChargeMetadataMissingUserId()
    {
        var userId = Guid.NewGuid();
        const string refundJson = """
        {
          "id": "evt_refund_1",
          "object": "event",
          "type": "charge.refunded",
          "data": {
            "object": {
              "id": "ch_no_meta_1",
              "object": "charge",
              "payment_intent": "pi_order_99",
              "amount": 10000,
              "amount_refunded": 4000,
              "currency": "usd",
              "metadata": {},
              "refunds": {
                "object": "list",
                "data": [
                  { "id": "re_partial_1", "object": "refund", "amount": 4000, "currency": "usd" }
                ]
              }
            }
          }
        }
        """;

        var config = new ConfigurationBuilder().Build();
        var stripeService = new StripeService(config, Mock.Of<ILogger<StripeService>>(), hostEnv: null);

        var paymentService = new Mock<IPaymentService>();
        paymentService.Setup(p => p.GetByOrderIdAsync("pi_order_99"))
            .ReturnsAsync(new Payment { UserId = userId, OrderId = "pi_order_99", Amount = 100m, Currency = "USD" });

        var ledger = new Mock<ILedgerService>();
        ledger.Setup(l => l.DebitAsync(userId, "USD", 40m, "STRIPE_REFUND", "re_partial_1", It.IsAny<string>()))
            .ReturnsAsync(true);

        var controller = new StripeController(stripeService, ledger.Object, paymentService.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        controller.HttpContext.Request.Headers["Stripe-Signature"] = "bypass_signature_for_testing";
        controller.HttpContext.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(refundJson));

        var res = await controller.StripeWebhook();

        res.Should().BeOfType<OkResult>();
        ledger.Verify(l => l.DebitAsync(userId, "USD", 40m, "STRIPE_REFUND", "re_partial_1", It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task BUGR2_02_WalletService_SendCrypto_PersistsTxHash_EvenWhenEstimateFeeThrowsAfterBroadcast()
    {
        var userId = Guid.NewGuid();
        var wallet = new Wallet { UserId = userId, BlockchainNetwork = "ETH_SEPOLIA", EncryptedPrivateKey = "enc", IsPrimary = true };

        var walletRepo = new Mock<IWalletRepository>();
        var txRepo = new Mock<ITransactionRepository>();
        var otp = new Mock<IOtpService>();
        var kv = new Mock<IKeyVaultService>();
        var eth = new Mock<IEthereumBlockchainService>();

        walletRepo.Setup(w => w.GetPrimaryWalletAsync(userId, "ETH_SEPOLIA")).ReturnsAsync(wallet);
        otp.Setup(o => o.VerifyOtpAsync(userId, OtpPurpose.TransactionConfirm, "123456")).ReturnsAsync(true);
        kv.Setup(k => k.DecryptPrivateKeyAsync("enc")).ReturnsAsync(new byte[] { 1, 2, 3 });
        eth.Setup(e => e.SendTransactionAsync(It.IsAny<byte[]>(), It.IsAny<string>(), 0.5m))
            .ReturnsAsync("0xBroadcastedOnChainTxHash");
        eth.Setup(e => e.EstimateFeeAsync())
            .ThrowsAsync(new HttpRequestException("RPC 429 on https://mainnet.infura.io/v3/SECRET_KEY_123"));

        var sut = new WalletService(
            walletRepo.Object,
            txRepo.Object,
            otp.Object,
            kv.Object,
            Mock.Of<ISolanaBlockchainService>(),
            eth.Object,
            Mock.Of<IBitcoinBlockchainService>(),
            Mock.Of<IPriceOracle>(),
            Mock.Of<ILedgerService>());

        var response = await sut.SendCryptoAsync(
            userId,
            new SendCryptoRequest("ETH_SEPOLIA", "0x71C7656EC7ab88b098defB751B7401B5f6d8976F", 0.5m, "123456"));

        response.Success.Should().BeTrue();
        response.TransactionHash.Should().Be("0xBroadcastedOnChainTxHash");
        txRepo.Verify(t => t.AddAsync(It.Is<Transaction>(x => x.BlockchainTxHash == "0xBroadcastedOnChainTxHash")), Times.Once);
    }

    [Fact]
    public async Task BUGR2_03_ExportMnemonic_AllowsPhoneOnlyVerifiedAccount_WithExplicitExportConfirmationAndOtp()
    {
        var phoneUser = new User
        {
            Email = "phone_abc@walletapp.internal",
            Phone = "+18095551234",
            PhoneVerified = true,
            PasswordHash = string.Empty,
            PasswordSalt = Array.Empty<byte>(),
            EncryptedMnemonic = "enc_mnemonic",
            IsActive = true
        };

        var userRepo = new Mock<IUserRepository>();
        var argon2 = new Mock<IArgon2Service>();
        var otp = new Mock<IOtpService>();
        var kv = new Mock<IKeyVaultService>();

        userRepo.Setup(r => r.GetByIdAsync(phoneUser.Id)).ReturnsAsync(phoneUser);
        otp.Setup(o => o.VerifyOtpAsync(phoneUser.Id, OtpPurpose.MnemonicExport, "998877")).ReturnsAsync(true);
        kv.Setup(k => k.DecryptPrivateKeyAsync("enc_mnemonic"))
            .ReturnsAsync(Encoding.UTF8.GetBytes("abandon abandon abandon abandon abandon abandon abandon abandon abandon abandon abandon about"));

        var handler = new ExportMnemonicCommandHandler(
            userRepo.Object,
            argon2.Object,
            otp.Object,
            kv.Object,
            Mock.Of<ILogger<ExportMnemonicCommand>>());

        var result = await handler.Handle(new ExportMnemonicCommand(phoneUser.Id, "EXPORTAR", "998877"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Mnemonic.Should().StartWith("abandon ");
    }

    [Fact]
    public async Task BUGR2_04_DeletePaymentMethod_ScrubsToken_AndDeactivatesTwinCard()
    {
        var userId = Guid.NewGuid();
        var method = new PaymentMethod
        {
            UserId = userId,
            PaymentToken = "pm_shared_nfc_1",
            IsActive = true,
            IsDefault = true
        };
        var twinCard = new Card
        {
            UserId = userId,
            CardToken = "pm_shared_nfc_1",
            IsActive = true,
            IsDefault = true
        };

        var pmRepo = new Mock<IPaymentMethodRepository>();
        var cardRepo = new Mock<ICardRepository>();
        var uow = new Mock<IUnitOfWork>();

        pmRepo.Setup(r => r.GetByIdAsync(method.Id)).ReturnsAsync(method);
        cardRepo.Setup(r => r.GetByTokenAsync("pm_shared_nfc_1")).ReturnsAsync(twinCard);

        var ctor = typeof(DeletePaymentMethodCommand).Assembly
            .GetType("WalletApp.Application.PaymentMethods.Commands.DeletePaymentMethod.DeletePaymentMethodCommandHandler")!
            .GetConstructors()[0];
        var ctorParams = ctor.GetParameters();
        var args = new object?[ctorParams.Length];
        args[0] = pmRepo.Object;
        args[1] = uow.Object;
        for (int i = 2; i < ctorParams.Length; i++)
        {
            if (ctorParams[i].ParameterType == typeof(ICardRepository)) args[i] = cardRepo.Object;
        }

        dynamic handler = ctor.Invoke(args);
        WalletApp.Shared.Result<bool> res = await handler.Handle(new DeletePaymentMethodCommand(userId, method.Id), CancellationToken.None);

        res.IsSuccess.Should().BeTrue();
        method.PaymentToken.Should().StartWith("del_");
        twinCard.IsActive.Should().BeFalse();
        twinCard.CardToken.Should().StartWith("del_");
    }

    [Fact]
    public async Task BUGR2_04_ProcessPayment_ScopesIdempotencyKeyAndOrderIdPerUser()
    {
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();

        var txRepo = new Mock<IPaymentTransactionRepository>();
        txRepo.Setup(r => r.GetByIdempotencyKeyAsync("order-1"))
            .ReturnsAsync(new PaymentTransaction { UserId = userA, IdempotencyKey = "order-1", TransactionReference = "ORD-A" });

        PaymentTransaction? capturedTx = null;
        txRepo.Setup(r => r.AddAsync(It.IsAny<PaymentTransaction>()))
            .Callback<PaymentTransaction>(tx => capturedTx = tx)
            .Returns(Task.CompletedTask);

        var provider = new Mock<IPaymentProvider>();
        provider.Setup(p => p.ProviderName).Returns("Stripe");
        provider.Setup(p => p.AuthorizeAsync(It.IsAny<WalletApp.Domain.Models.PaymentAuthorizationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WalletApp.Domain.Models.PaymentAuthorizationResult(
                IsSuccess: true,
                TransactionReference: "TX-B",
                ProviderTransactionId: "pi_b_1",
                Amount: 10m,
                Currency: "USD",
                Status: PaymentTransactionStatus.Completed,
                Provider: "Stripe"));

        var handler = new WalletApp.Application.Payments.Commands.ProcessPayment.ProcessPaymentCommandHandler(
            provider.Object,
            txRepo.Object,
            Mock.Of<IUnitOfWork>(),
            Mock.Of<ILogger<WalletApp.Application.Payments.Commands.ProcessPayment.ProcessPaymentCommandHandler>>());

        var result = await handler.Handle(
            new WalletApp.Application.Payments.Commands.ProcessPayment.ProcessPaymentCommand(
                userB,
                new CreatePaymentRequest { OrderId = "order-1", Amount = 10m, Currency = "USD", PaymentToken = "pm_b_1" },
                "order-1"),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        capturedTx.Should().NotBeNull();
        capturedTx!.IdempotencyKey.Should().Be($"{userB:N}:order-1");
        capturedTx.TransactionReference.Should().StartWith(userB.ToString("N")[..12].ToUpperInvariant() + ":");
    }

    [Fact]
    public async Task BUGR2_06_OtpNotificationService_DoesNotThrow_WhenPrimaryEmailSucceedsAndSecondarySmsFails()
    {
        var emailSender = new Mock<IEmailSender>();
        var smsSender = new Mock<ISmsSender>();
        smsSender.Setup(s => s.SendAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("Twilio sandbox limit reached"));

        var sut = new WalletApp.Infrastructure.External.Notifications.OtpNotificationService(
            emailSender.Object,
            smsSender.Object);

        Func<Task> act = () => sut.SendOtpAsync("user@example.com", "+18095550001", "123456", OtpPurpose.AccountActivation);
        await act.Should().NotThrowAsync();
        emailSender.Verify(e => e.SendAsync("user@example.com", It.IsAny<string>(), It.IsAny<string>()), Times.Once);
    }
}
