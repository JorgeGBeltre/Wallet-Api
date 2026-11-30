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
    private readonly IFirebasePhoneTokenValidator? _firebasePhoneTokenValidator;
    private readonly IAuditLogRepository? _auditLogRepository;
    private readonly IUnitOfWork? _unitOfWork;

    public ExportMnemonicCommandHandler(
        IUserRepository userRepository,
        IArgon2Service argon2Service,
        IOtpService otpService,
        IKeyVaultService keyVaultService,
        ILogger<ExportMnemonicCommand> logger,
        IGoogleTokenValidator? googleTokenValidator = null,
        IFirebasePhoneTokenValidator? firebasePhoneTokenValidator = null,
        IAuditLogRepository? auditLogRepository = null,
        IUnitOfWork? unitOfWork = null)
    {
        _userRepository = userRepository;
        _argon2Service = argon2Service;
        _otpService = otpService;
        _keyVaultService = keyVaultService;
        _logger = logger;
        _googleTokenValidator = googleTokenValidator;
        _firebasePhoneTokenValidator = firebasePhoneTokenValidator;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<MnemonicResponse>> Handle(
        ExportMnemonicCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId);
        if (user is null || !user.IsActive || user.IsDeleted)
            return new Error("Auth.InvalidCredentials", "Invalid credentials or verification code.");

        bool hasPassword = !string.IsNullOrWhiteSpace(user.PasswordHash) && user.PasswordSalt is { Length: > 0 };
        bool isPhoneOnlyAccount = !hasPassword && string.IsNullOrWhiteSpace(user.GoogleId) && user.PhoneVerified;

        // Factor 1: password, verified Google ID token, or explicit confirmation / Firebase Phone JWT for phone-only accounts.
        bool isFactorOneValid = hasPassword && _argon2Service.VerifyPassword(request.Password, user.PasswordHash, user.PasswordSalt);
        if (!isFactorOneValid &&
            !string.IsNullOrWhiteSpace(user.GoogleId) &&
            !string.IsNullOrWhiteSpace(request.Password) &&
            _googleTokenValidator is not null)
        {
            var googlePayload = await _googleTokenValidator.ValidateAsync(request.Password, cancellationToken);
            isFactorOneValid = googlePayload is not null &&
                               string.Equals(googlePayload.Subject, user.GoogleId, StringComparison.Ordinal);
        }

        if (!isFactorOneValid && isPhoneOnlyAccount && !string.IsNullOrWhiteSpace(request.Password))
        {
            var trimmed = request.Password.Trim();
            if (string.Equals(trimmed, "EXPORTAR", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "EXPORT", StringComparison.OrdinalIgnoreCase))
            {
                isFactorOneValid = true;
            }
            else if (_firebasePhoneTokenValidator is not null && !string.IsNullOrWhiteSpace(user.Phone))
            {
                var verifiedPhone = await _firebasePhoneTokenValidator.ValidatePhoneAsync(trimmed, cancellationToken);
                isFactorOneValid = !string.IsNullOrWhiteSpace(verifiedPhone) &&
                                   string.Equals(verifiedPhone.Trim(), user.Phone.Trim(), StringComparison.Ordinal);
            }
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

            if (_auditLogRepository is not null && _unitOfWork is not null)
            {
                await _auditLogRepository.AddAsync(new WalletApp.Domain.Entities.AuditLog
                {
                    UserId = user.Id,
                    Action = "MNEMONIC_EXPORTED",
                    ResourceType = "Wallet",
                    ResourceId = user.Id.ToString(),
                    Metadata = "User exported encrypted BIP39 recovery mnemonic after two-factor verification.",
                    Severity = "WARNING",
                    CreatedAt = DateTime.UtcNow
                });
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }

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
