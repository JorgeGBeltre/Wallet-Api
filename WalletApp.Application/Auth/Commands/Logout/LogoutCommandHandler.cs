using MediatR;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.Logout;

internal sealed class LogoutCommandHandler : IRequestHandler<LogoutCommand, Result>
{
    private readonly IUserSessionRepository _sessionRepository;
    private readonly IUnitOfWork _unitOfWork;

    public LogoutCommandHandler(IUserSessionRepository sessionRepository, IUnitOfWork unitOfWork)
    {
        _sessionRepository = sessionRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result> Handle(LogoutCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return Result.Success();

        var activeSessions = request.UserId.HasValue
            ? await _sessionRepository.FindAsync(s => s.UserId == request.UserId.Value && s.IsActive && s.ExpiresAt > DateTime.UtcNow)
            : await _sessionRepository.FindAsync(s => s.IsActive && s.ExpiresAt > DateTime.UtcNow);

        foreach (var session in activeSessions)
        {
            if (BCrypt.Net.BCrypt.Verify(request.RefreshToken, session.RefreshTokenHash))
            {
                session.IsActive = false;
                _sessionRepository.Update(session);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                return Result.Success();
            }
        }

        return new Error("Token.RefreshInvalid", "Invalid refresh token.");
    }
}
