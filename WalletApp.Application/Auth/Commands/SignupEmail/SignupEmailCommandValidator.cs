using FluentValidation;

namespace WalletApp.Application.Auth.Commands.SignupEmail;

public sealed class SignupEmailCommandValidator : AbstractValidator<SignupEmailCommand>
{
    public SignupEmailCommandValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Email is required.")
            .EmailAddress().WithMessage("A valid email address is required.")
            .MaximumLength(254).WithMessage("Email must not exceed 254 characters.")
            .Must(email => !email.Trim().EndsWith("@walletapp.internal", System.StringComparison.OrdinalIgnoreCase))
            .WithMessage("This email domain is reserved.");

        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("Password is required.")
            .MinimumLength(8).WithMessage("Password must be at least 8 characters long.")
            .MaximumLength(128).WithMessage("Password must not exceed 128 characters.");

        RuleFor(x => x.FullName)
            .NotEmpty().WithMessage("Full name is required.")
            .MaximumLength(100).WithMessage("Full name must not exceed 100 characters.");
    }
}
