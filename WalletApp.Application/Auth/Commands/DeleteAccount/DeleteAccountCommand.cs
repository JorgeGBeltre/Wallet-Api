using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.DeleteAccount;

public sealed record DeleteAccountCommand(
    Guid UserId,
    string? Password,
    string? GoogleIdToken,
    string? Confirmation,
    string IpAddress) : IRequest<Result>;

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

    public DeleteAccountCommandHandler(
        IUserRepository userRepository,
        IUserSessionRepository sessionRepository,
        ICardRepository cardRepository,
        IArgon2Service argon2Service,
        ITokenBlacklist tokenBlacklist,
        IAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork,
        IGoogleTokenValidator? googleTokenValidator = null)
    {
        _userRepository = userRepository;
        _sessionRepository = sessionRepository;
        _cardRepository = cardRepository;
        _argon2Service = argon2Service;
        _tokenBlacklist = tokenBlacklist;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
        _googleTokenValidator = googleTokenValidator;
    }

    public async Task<Result> Handle(DeleteAccountCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId);
        if (user is null)
            return new Error("User.NotFound", "User not found.");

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

        if (!verified && !hasPassword)
        {
            var confirmation = request.Confirmation?.Trim();
            verified = string.Equals(confirmation, "DELETE", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(confirmation, "ELIMINAR", StringComparison.OrdinalIgnoreCase);
        }

        if (!verified)
        {
            return hasPassword
                ? new Error("Auth.InvalidCredentials", "Invalid password or authentication credential.")
                : new Error("Auth.ConfirmationRequired", "Explicit confirmation is required to delete this account.");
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

