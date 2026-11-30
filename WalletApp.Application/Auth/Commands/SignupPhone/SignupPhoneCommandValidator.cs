using System.Text.RegularExpressions;
using FluentValidation;

namespace WalletApp.Application.Auth.Commands.SignupPhone;

public sealed class SignupPhoneCommandValidator : AbstractValidator<SignupPhoneCommand>
{
    private static readonly Regex E164Regex = new(@"^\+[1-9]\d{1,14}$", RegexOptions.Compiled);

    public SignupPhoneCommandValidator()
    {
        RuleFor(x => x.Phone)
            .NotEmpty().WithMessage("Phone number is required.")
            .Must(phone => E164Regex.IsMatch(phone.Trim()))
            .WithMessage("Phone number must follow international E.164 format (e.g., +18095551234).");

        RuleFor(x => x.Email)
            .EmailAddress()
            .Must(email => !email!.Trim().EndsWith("@walletapp.internal", System.StringComparison.OrdinalIgnoreCase))
            .When(x => !string.IsNullOrWhiteSpace(x.Email))
            .WithMessage("A valid non-reserved email address is required when provided.");
    }
}
