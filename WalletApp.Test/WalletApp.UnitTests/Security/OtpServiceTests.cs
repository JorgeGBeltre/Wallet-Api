using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using WalletApp.Infrastructure.Security.Services;

namespace WalletApp.UnitTests.Security;

public sealed class OtpServiceTests
{
    private readonly Mock<IOtpCodeRepository> _repo = new();
    private readonly OtpService _sut;
    private readonly Guid _userId = Guid.NewGuid();

    public OtpServiceTests() => _sut = new OtpService(_repo.Object);

    private static OtpCode OtpFor(string plainCode, int attempts = 0, int maxAttempts = 3)
        => new()
        {
            CodeHash = BCrypt.Net.BCrypt.HashPassword(plainCode),
            Purpose = OtpPurpose.AccountActivation,
            ExpiresAt = DateTime.UtcNow.AddMinutes(5),
            Attempts = attempts,
            MaxAttempts = maxAttempts
        };

    [Fact]
    public async Task VerifyOtpAsync_WhenNoActiveOtp_ReturnsFalse()
    {
        _repo.Setup(r => r.GetActiveOtpAsync(_userId, OtpPurpose.AccountActivation))
             .ReturnsAsync((OtpCode?)null);

        var result = await _sut.VerifyOtpAsync(_userId, OtpPurpose.AccountActivation, "123456");

        result.Should().BeFalse();
    }

    [Fact]
    public async Task VerifyOtpAsync_WithCorrectCode_ReturnsTrueAndMarksUsed()
    {
        var otp = OtpFor("654321");
        _repo.Setup(r => r.GetActiveOtpAsync(_userId, OtpPurpose.AccountActivation)).ReturnsAsync(otp);

        var result = await _sut.VerifyOtpAsync(_userId, OtpPurpose.AccountActivation, "654321");

        result.Should().BeTrue();
        otp.UsedAt.Should().NotBeNull();
        _repo.Verify(r => r.SaveChangesAsync(), Times.Once);
    }

    [Fact]
    public async Task VerifyOtpAsync_WithWrongCode_IncrementsAttemptsAndReturnsFalse()
    {
        var otp = OtpFor("654321");
        _repo.Setup(r => r.GetActiveOtpAsync(_userId, OtpPurpose.AccountActivation)).ReturnsAsync(otp);

        var result = await _sut.VerifyOtpAsync(_userId, OtpPurpose.AccountActivation, "000000");

        result.Should().BeFalse();
        otp.Attempts.Should().Be(1);
    }

    [Fact]
    public async Task VerifyOtpAsync_WhenMaxAttemptsReached_ReturnsFalseWithoutVerifying()
    {
        var otp = OtpFor("654321", attempts: 3, maxAttempts: 3);
        _repo.Setup(r => r.GetActiveOtpAsync(_userId, OtpPurpose.AccountActivation)).ReturnsAsync(otp);

        // Even the correct code must be rejected once the brute-force limit is hit.
        var result = await _sut.VerifyOtpAsync(_userId, OtpPurpose.AccountActivation, "654321");

        result.Should().BeFalse();
    }
}
