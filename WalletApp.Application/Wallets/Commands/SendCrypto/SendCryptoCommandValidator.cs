using System.Collections.Generic;
using FluentValidation;

namespace WalletApp.Application.Wallets.Commands.SendCrypto;

public sealed class SendCryptoCommandValidator : AbstractValidator<SendCryptoCommand>
{
    private static readonly HashSet<string> ValidNetworks =
    [
        "ETH", "ETH_MAINNET", "ETH_SEPOLIA", "USDC_ETH",
        "BTC", "BTC_MAINNET", "BTC_TESTNET",
        "SOL", "SOL_MAINNET", "SOL_DEVNET", "USDC_SOL",
        "POLYGON_MAINNET", "AVAX_MAINNET"
    ];

    public SendCryptoCommandValidator()
    {
        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage("UserId is required.");

        RuleFor(x => x.BlockchainNetwork)
            .NotEmpty().WithMessage("Blockchain network is required.")
            .Must(n => ValidNetworks.Contains(n.ToUpperInvariant()))
            .WithMessage($"Blockchain network must be one of: {string.Join(", ", ValidNetworks)}.");

        RuleFor(x => x.ToAddress)
            .NotEmpty().WithMessage("Destination address is required.")
            .MaximumLength(255).WithMessage("Address too long.");

        RuleFor(x => x.Amount)
            .GreaterThan(0).WithMessage("Amount must be greater than zero.");

        RuleFor(x => x.OtpCode)
            .NotEmpty().WithMessage("OTP confirmation is required.")
            .Length(6).WithMessage("OTP must be exactly 6 digits.");
    }
}
