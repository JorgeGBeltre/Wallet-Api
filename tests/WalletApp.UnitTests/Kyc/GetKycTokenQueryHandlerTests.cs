using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Application.Kyc.Queries.GetKycToken;
using WalletApp.Application.Services;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.UnitTests.Kyc;

public sealed class GetKycTokenQueryHandlerTests
{
    [Fact]
    public async Task Handle_WhenServiceReportsNotConfigured_ReturnsNotConfiguredFailure_NotAToken()
    {
        var kycService = new Mock<IKycService>();
        kycService.Setup(s => s.GenerateSdkTokenAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Failure<KycTokenResponse>(
                new Error("Kyc.NotConfigured", "Identity verification is not available yet.")));
        var handler = new GetKycTokenQueryHandler(kycService.Object);

        var result = await handler.Handle(new GetKycTokenQuery(Guid.NewGuid()), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Kyc.NotConfigured");
        result.Error.Description.Should().NotContain("token");
    }

    [Fact]
    public async Task Handle_WhenServiceReturnsAToken_PropagatesItAsSuccess()
    {
        // Configured-provider branch is out of scope (no real Sumsub/Veriff creds exist yet).
        // This stubs IKycService directly to prove the handler is a transparent passthrough,
        // so once a real provider is wired into KycService this path will "just work".
        var kycService = new Mock<IKycService>();
        var token = new KycTokenResponse { SdkToken = "real-provider-token", Provider = "Sumsub" };
        kycService.Setup(s => s.GenerateSdkTokenAsync(It.IsAny<Guid>()))
            .ReturnsAsync(Result.Success(token));
        var handler = new GetKycTokenQueryHandler(kycService.Object);

        var result = await handler.Handle(new GetKycTokenQuery(Guid.NewGuid()), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.SdkToken.Should().Be("real-provider-token");
    }
}

/// <summary>
/// Exercises the real <see cref="KycService.GenerateSdkTokenAsync"/> logic (not a mock) to prove
/// that with no "Kyc:Provider"/"Kyc:ApiToken" configured, it returns the honest NotConfigured
/// failure instead of ever fabricating a token string.
/// </summary>
public sealed class KycServiceGenerateSdkTokenTests
{
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IAuditLogRepository> _audit = new();
    private readonly Mock<IUnitOfWork> _uow = new();
    private readonly Mock<IKycProviderClient> _providerClient = new();

    private KycService BuildService() =>
        new(_users.Object, _audit.Object, _uow.Object, _providerClient.Object);

    [Fact]
    public async Task GenerateSdkToken_WhenNoProviderConfigured_ReturnsNotConfiguredFailure()
    {
        var user = new User { KycStatus = "PENDING" };
        _users.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _providerClient.Setup(c => c.IsConfigured).Returns(false);
        var sut = BuildService();

        var result = await sut.GenerateSdkTokenAsync(user.Id);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Kyc.NotConfigured");
        result.Error.Should().Be(KycService.NotConfiguredError);
        _providerClient.Verify(c => c.GetSdkTokenAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task GenerateSdkToken_NeverReturnsASimulatedTokenString()
    {
        var user = new User { KycStatus = "PENDING" };
        _users.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _providerClient.Setup(c => c.IsConfigured).Returns(false);
        var sut = BuildService();

        var result = await sut.GenerateSdkTokenAsync(user.Id);

        // Regression guard for the fabricated "simulated_sumsub_sdk_token_*" that used to ship.
        result.IsFailure.Should().BeTrue();
        var act = () => result.Value;
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task GenerateSdkToken_WhenUserDoesNotExist_Throws()
    {
        var sut = BuildService();

        var act = () => sut.GenerateSdkTokenAsync(Guid.NewGuid());

        await act.Should().ThrowAsync<KeyNotFoundException>();
    }
}
