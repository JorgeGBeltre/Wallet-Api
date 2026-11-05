using System;
using System.Text;
using MediatR;
using Microsoft.Extensions.Logging;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Wallets.Commands.ExportMnemonic;

/// <summary>
/// Reveals the user's real BIP39 recovery mnemonic. This is the wallet's master secret,
/// so it is gated behind BOTH factors: Factor 1 (account password or verified Google ID token)
/// AND Factor 2 (a fresh, single-purpose <see cref="OtpPurpose.MnemonicExport"/> OTP).
/// </summary>
public sealed record ExportMnemonicCommand(Guid UserId, string Password, string Code)
    : IRequest<Result<MnemonicResponse>>;

internal sealed class ExportMnemonicCommandHandler
    : IRequestHandler<ExportMnemonicCommand, Result<MnemonicResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly IArgon2Service _argon2Service;
    private readonly IOtpService _otpService;
    private readonly IKeyVaultService _keyVaultService;
    private readonly ILogger<ExportMnemonicCommand> _logger;
    private readonly IGoogleTokenValidator? _googleTokenValidator;

    public ExportMnemonicCommandHandler(
        IUserRepository userRepository,
        IArgon2Service argon2Service,
        IOtpService otpService,
        IKeyVaultService keyVaultService,
        ILogger<ExportMnemonicCommand> logger,
        IGoogleTokenValidator? googleTokenValidator = null)
    {
        _userRepository = userRepository;
        _argon2Service = argon2Service;
        _otpService = otpService;
        _keyVaultService = keyVaultService;
        _logger = logger;
        _googleTokenValidator = googleTokenValidator;
    }

    public async Task<Result<MnemonicResponse>> Handle(
        ExportMnemonicCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId);
        if (user is null)
            return new Error("Auth.InvalidCredentials", "Invalid credentials or verification code.");

        // Factor 1: password (or verified Google ID token for Google-linked accounts).
        // Wrong Factor 1 -> generic auth error, never proceed to OTP verification or decryption.
        bool isFactorOneValid = _argon2Service.VerifyPassword(request.Password, user.PasswordHash, user.PasswordSalt);
        if (!isFactorOneValid &&
            !string.IsNullOrWhiteSpace(user.GoogleId) &&
            !string.IsNullOrWhiteSpace(request.Password) &&
            _googleTokenValidator is not null)
        {
            var googlePayload = await _googleTokenValidator.ValidateAsync(request.Password, cancellationToken);
            isFactorOneValid = googlePayload is not null &&
                               string.Equals(googlePayload.Subject, user.GoogleId, StringComparison.Ordinal);
        }

        if (!isFactorOneValid)
            return new Error("Auth.InvalidCredentials", "Invalid credentials or verification code.");

        // Factor 2: a fresh OTP issued specifically for mnemonic export.
        bool isOtpValid = await _otpService.VerifyOtpAsync(user.Id, OtpPurpose.MnemonicExport, request.Code);
        if (!isOtpValid)
            return new Error("Auth.InvalidCredentials", "Invalid credentials or verification code.");

        if (string.IsNullOrEmpty(user.EncryptedMnemonic))
            return new Error("Mnemonic.NotAvailable", "Mnemonic not available for this account.");

        var mnemonicBytes = await _keyVaultService.DecryptPrivateKeyAsync(user.EncryptedMnemonic);
        try
        {
            var mnemonic = Encoding.UTF8.GetString(mnemonicBytes);

            // Audit that an export happened, WITHOUT ever logging the secret itself.
            _logger.LogInformation("mnemonic exported for user {UserId}", user.Id);

            return new MnemonicResponse(mnemonic);
        }
        finally
        {
            Array.Clear(mnemonicBytes, 0, mnemonicBytes.Length);
        }
    }
}
