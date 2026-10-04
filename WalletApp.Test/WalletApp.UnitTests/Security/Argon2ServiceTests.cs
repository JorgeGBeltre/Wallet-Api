using FluentAssertions;
using WalletApp.Infrastructure.Security.Services;
using Xunit;

namespace WalletApp.UnitTests.Security;

public sealed class Argon2ServiceTests
{
    private readonly Argon2Service _argon2Service = new();

    [Fact]
    public void HashPassword_And_VerifyPassword_WorkCorrectly()
    {
        var password = "Admin@123!";
        var salt = new byte[] { 0xA, 0xB, 0xC, 0xD, 0xE, 0xF, 0x1, 0x2, 0x3, 0x4, 0x5, 0x6, 0x7, 0x8, 0x9, 0x0 };

        var hash = _argon2Service.HashPassword(password, salt);

        hash.Should().NotBeNullOrEmpty();
        _argon2Service.VerifyPassword(password, hash, salt).Should().BeTrue();
        _argon2Service.VerifyPassword("WrongPassword", hash, salt).Should().BeFalse();

        hash.Should().Be("V+4TB0rPChg9PZDtiFrGOly+O/RMrJSA62/pfYFgjmg=");
    }
}
