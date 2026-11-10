using FluentAssertions;
using WalletApp.Application.Auth.Commands.Register;

namespace WalletApp.UnitTests.Auth;

public sealed class RegisterUserCommandValidatorTests
{
    private readonly RegisterUserCommandValidator _validator = new();

    [Theory]
    [InlineData("", "Password1!", "Name", "+18095551234")]
    [InlineData("notanemail", "Password1!", "Name", "+18095551234")]
    [InlineData("a@b.com", "short", "Name", "+18095551234")]
    [InlineData("a@b.com", "alllowercase1!", "Name", "+18095551234")]
    [InlineData("a@b.com", "ALLUPPERCASE1!", "Name", "+18095551234")]
    [InlineData("a@b.com", "NoSpecialChar1", "Name", "+18095551234")]
    [InlineData("a@b.com", "NoNumber!Upper", "Name", "+18095551234")]
    [InlineData("a@b.com", "Password1!", "", "+18095551234")]
    [InlineData("a@b.com", "Password1!", "Name", "notaphone")]
    public async Task Validate_WithInvalidInput_ReturnsErrors(
        string email, string password, string fullName, string phone)
    {
        var command = new RegisterUserCommand(email, password, fullName, phone);
        var result = await _validator.ValidateAsync(command);
        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Validate_WithValidInput_ReturnsSuccess()
    {
        var command = new RegisterUserCommand(
            "valid@example.com", "ValidPass1!", "Valid Name", "+18095551234");
        var result = await _validator.ValidateAsync(command);
        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Validate_WithoutPhone_ReturnsSuccess(string? phone)
    {
        var command = new RegisterUserCommand(
            "emailonly@example.com", "ValidPass1!", "Email Only User", phone);
        var result = await _validator.ValidateAsync(command);
        result.IsValid.Should().BeTrue();
    }
}
