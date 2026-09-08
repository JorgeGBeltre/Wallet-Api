using System;
using FluentAssertions;
using WalletApp.Application.Auth.Commands.ChangePassword;
using Xunit;

namespace WalletApp.UnitTests.Auth;

public sealed class ChangePasswordCommandValidatorTests
{
    private readonly ChangePasswordCommandValidator _validator = new();

    [Fact]
    public void Validate_ValidCommand_Passes()
    {
        var command = new ChangePasswordCommand(Guid.NewGuid(), "OldPass123!", "NewPass123!@");
        var result = _validator.Validate(command);
        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_EmptyUserId_Fails()
    {
        var command = new ChangePasswordCommand(Guid.Empty, "OldPass123!", "NewPass123!@");
        var result = _validator.Validate(command);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(ChangePasswordCommand.UserId));
    }

    [Fact]
    public void Validate_SamePassword_Fails()
    {
        var command = new ChangePasswordCommand(Guid.NewGuid(), "SamePass123!", "SamePass123!");
        var result = _validator.Validate(command);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.ErrorMessage.Contains("New password cannot be the same"));
    }

    [Theory]
    [InlineData("short1!")]           // < 8 chars
    [InlineData("nouppercase123!")]    // no uppercase
    [InlineData("NOLOWERCASE123!")]    // no lowercase
    [InlineData("NoDigitsAtAll!")]     // no digit
    [InlineData("NoSpecialChars123")]  // no special char
    public void Validate_WeakPassword_Fails(string weakPassword)
    {
        var command = new ChangePasswordCommand(Guid.NewGuid(), "OldPass123!", weakPassword);
        var result = _validator.Validate(command);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(ChangePasswordCommand.NewPassword));
    }
}
