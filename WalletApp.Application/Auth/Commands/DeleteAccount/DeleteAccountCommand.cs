using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.DeleteAccount;

public sealed record RequestAccountDeletionOtpCommand(Guid UserId, string? IpAddress = null) : IRequest<Result>;

public sealed class RequestAccountDeletionOtpCommandHandler : IRequestHandler<RequestAccountDeletionOtpCommand, Result>
{
    private readonly IUserRepository _userRepository;
    private readonly IOtpService _otpService;
    private readonly IOtpNotificationService _otpNotificationService;

    public RequestAccountDeletionOtpCommandHandler(
        IUserRepository userRepository,
        IOtpService otpService,
        IOtpNotificationService otpNotificationService)
    {
        _userRepository = userRepository;
        _otpService = otpService;
        _otpNotificationService = otpNotificationService;
    }

    public async Task<Result> Handle(RequestAccountDeletionOtpCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId);
        if (user is null)
            return new Error("User.NotFound", "User not found.");

        var otp = await _otpService.GenerateOtpAsync(user.Id, OtpPurpose.AccountDeletion, request.IpAddress);
        var emailTarget = !string.IsNullOrWhiteSpace(user.Email) && !user.Email.EndsWith("@walletapp.internal", StringComparison.OrdinalIgnoreCase)
            ? user.Email
            : null;
        var phoneTarget = user.PhoneVerified && !string.IsNullOrWhiteSpace(user.Phone) ? user.Phone : null;

        await _otpNotificationService.SendOtpAsync(emailTarget, phoneTarget, otp, OtpPurpose.AccountDeletion);
        return Result.Success();
    }
}

public sealed record DeleteAccountCommand(
    Guid UserId,
    string? Password,
    string? GoogleIdToken,
    string? Confirmation,
    string IpAddress,
    string? OtpCode = null) : IRequest<Result>;

public sealed class DeleteAccountCommandHandler : IRequestHandler<DeleteAccountCommand, Result>
{
    private readonly IUserRepository _userRepository;
    private readonly IUserSessionRepository _sessionRepository;
    private readonly ICardRepository _cardRepository;
    private readonly IArgon2Service _argon2Service;
    private readonly ITokenBlacklist _tokenBlacklist;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IGoogleTokenValidator? _googleTokenValidator;
    private readonly IOtpService? _otpService;
    private readonly IPaymentMethodRepository? _paymentMethodRepository;
    private readonly IWalletRepository? _walletRepository;

    public DeleteAccountCommandHandler(
        IUserRepository userRepository,
        IUserSessionRepository sessionRepository,
        ICardRepository cardRepository,
        IArgon2Service argon2Service,
        ITokenBlacklist tokenBlacklist,
        IAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork,
        IGoogleTokenValidator? googleTokenValidator = null,
        IOtpService? otpService = null,
        IPaymentMethodRepository? paymentMethodRepository = null,
        IWalletRepository? walletRepository = null)
    {
        _userRepository = userRepository;
        _sessionRepository = sessionRepository;
        _cardRepository = cardRepository;
        _argon2Service = argon2Service;
        _tokenBlacklist = tokenBlacklist;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
        _googleTokenValidator = googleTokenValidator;
        _otpService = otpService;
        _paymentMethodRepository = paymentMethodRepository;
        _walletRepository = walletRepository;
    }

    public async Task<Result> Handle(DeleteAccountCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId);
        if (user is null)
            return new Error("User.NotFound", "User not found.");

        bool isExternalOrPhoneAccount = !string.IsNullOrWhiteSpace(user.GoogleId) ||
                                        user.Email.EndsWith("@walletapp.internal", StringComparison.OrdinalIgnoreCase);
        bool hasPassword = !string.IsNullOrWhiteSpace(user.PasswordHash) && user.PasswordSalt is { Length: > 0 };
        bool verified = false;

        if (hasPassword && !string.IsNullOrWhiteSpace(request.Password))
        {
            verified = _argon2Service.VerifyPassword(request.Password, user.PasswordHash, user.PasswordSalt);
        }

        if (!verified &&
            !string.IsNullOrWhiteSpace(user.GoogleId) &&
            _googleTokenValidator is not null)
        {
            var tokenCandidate = !string.IsNullOrWhiteSpace(request.GoogleIdToken)
                ? request.GoogleIdToken
                : request.Password;

            if (!string.IsNullOrWhiteSpace(tokenCandidate))
            {
                var payload = await _googleTokenValidator.ValidateAsync(tokenCandidate, cancellationToken);
                verified = payload is not null &&
                           string.Equals(payload.Subject, user.GoogleId, StringComparison.Ordinal);
            }
        }

        // Dedicated AccountDeletion OTP allows verified OAuth/Phone accounts (including legacy accounts
        // created with auto-generated placeholder password hashes) to confirm deletion securely.
        if (!verified && _otpService is not null)
        {
            var otpCandidate = !string.IsNullOrWhiteSpace(request.OtpCode)
                ? request.OtpCode.Trim()
                : request.Password?.Trim();

            if (!string.IsNullOrWhiteSpace(otpCandidate) && otpCandidate.Length == 6)
            {
                verified = await _otpService.VerifyOtpAsync(user.Id, OtpPurpose.AccountDeletion, otpCandidate);
            }
        }

        if (!verified && (!hasPassword || isExternalOrPhoneAccount))
        {
            var confirmation = request.Confirmation?.Trim();
            if (!hasPassword &&
                (string.Equals(confirmation, "DELETE", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(confirmation, "ELIMINAR", StringComparison.OrdinalIgnoreCase)))
            {
                verified = true;
            }
        }

        if (!verified)
        {
            return hasPassword && !isExternalOrPhoneAccount
                ? new Error("Auth.InvalidCredentials", "Invalid password or authentication credential.")
                : new Error("Auth.ConfirmationRequired", "Explicit confirmation, Google verification, or deletion code is required to delete this account.");
        }

        var activeSessions = await _sessionRepository.FindAsync(s => s.UserId == user.Id && s.IsActive);
        foreach (var session in activeSessions)
        {
            session.IsActive = false;
            _sessionRepository.Update(session);
        }

        var cards = await _cardRepository.FindAsync(c => c.UserId == user.Id);
        foreach (var card in cards)
        {
            card.IsDefault = false;
            card.IsActive = false;
            card.CardholderName = "Deleted";
            card.BillingAddress = string.Empty;
            card.CardToken = $"del_{card.Id:N}";
            card.IsDeleted = true;
            card.DeletedAt = DateTime.UtcNow;
            _cardRepository.Remove(card);
        }

        if (_paymentMethodRepository is not null)
        {
            var methods = await _paymentMethodRepository.FindAsync(m => m.UserId == user.Id);
            foreach (var method in methods)
            {
                method.IsDefault = false;
                method.IsActive = false;
                method.CardholderName = "Deleted";
                method.PaymentToken = $"del_{method.Id:N}";
                method.ProviderPaymentMethodId = null;
                method.ProviderCustomerId = null;
                _paymentMethodRepository.Remove(method);
            }
        }

        if (user.Wallets is not null)
        {
            foreach (var wallet in user.Wallets)
            {
                wallet.EncryptedPrivateKey = string.Empty;
                wallet.IsPrimary = false;
                _walletRepository?.Remove(wallet);
            }
        }

        await _tokenBlacklist.RevokeUserTokensAsync(user.Id, TimeSpan.FromDays(1), cancellationToken);

        // Anonymize PII and clear secrets while preserving primary key for financial ledger_entries / audit_logs
        user.Email = $"deleted_{user.Id:N}@deleted.invalid";
        user.Phone = string.Empty;
        user.FullName = "Deleted User";
        user.GoogleId = null;
        user.GoogleSubject = null;
        user.PasswordHash = string.Empty;
        user.PasswordSalt = Array.Empty<byte>();
        user.TotpEnabled = false;
        user.TotpSecret = null;
        user.EncryptedMnemonic = null;
        user.IsActive = false;
        user.AccountStatus = "DELETED";
        user.IsDeleted = true;
        user.DeletedAt = DateTime.UtcNow;
        user.UpdatedAt = DateTime.UtcNow;
        _userRepository.Remove(user);

        await _auditLogRepository.AddAsync(new AuditLog
        {
            UserId = user.Id,
            Action = "ACCOUNT_DELETED",
            IpAddress = string.IsNullOrWhiteSpace(request.IpAddress) ? "127.0.0.1" : request.IpAddress,
            Metadata = "User permanently deleted their account and scrubbed PII.",
            Severity = "WARNING",
            CreatedAt = DateTime.UtcNow
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}

