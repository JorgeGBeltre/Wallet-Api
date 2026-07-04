using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Events;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.GoogleLogin;

internal sealed class GoogleLoginCommandHandler : IRequestHandler<GoogleLoginCommand, Result<AuthResponse>>
{
    private readonly IGoogleTokenValidator _googleTokenValidator;
    private readonly IUserRepository _userRepository;
    private readonly IUserSessionRepository _sessionRepository;
    private readonly ITokenService _tokenService;
    private readonly IWalletService _walletService;
    private readonly IArgon2Service _argon2Service;
    private readonly IUnitOfWork _unitOfWork;

    public GoogleLoginCommandHandler(
        IGoogleTokenValidator googleTokenValidator,
        IUserRepository userRepository,
        IUserSessionRepository sessionRepository,
        ITokenService tokenService,
        IWalletService walletService,
        IArgon2Service argon2Service,
        IUnitOfWork unitOfWork)
    {
        _googleTokenValidator = googleTokenValidator;
        _userRepository = userRepository;
        _sessionRepository = sessionRepository;
        _tokenService = tokenService;
        _walletService = walletService;
        _argon2Service = argon2Service;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<AuthResponse>> Handle(GoogleLoginCommand request, CancellationToken cancellationToken)
    {
        var payload = await _googleTokenValidator.ValidateAsync(request.IdToken, cancellationToken);
        if (payload is null)
            return new Error("Auth.InvalidGoogleToken", "Invalid Google token.");

        var user = await _userRepository.GetByGoogleIdAsync(payload.Subject)
                   ?? await _userRepository.GetByEmailAsync(payload.Email);

        if (user is null)
        {
            var salt = new byte[16];
            System.Security.Cryptography.RandomNumberGenerator.Fill(salt);

            user = new User
            {
                Email = payload.Email.ToLowerInvariant(),
                FullName = payload.Name ?? payload.Email,
                GoogleId = payload.Subject,
                PasswordHash = _argon2Service.HashPassword(Guid.NewGuid().ToString(), salt),
                PasswordSalt = salt,
                IsActive = true,
                KycStatus = "PENDING"
            };

            user.RaiseDomainEvent(UserRegisteredDomainEvent.Create(user.Id, user.Email, user.FullName));

            await _userRepository.AddAsync(user);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            await _walletService.CreateHdWalletsForUserAsync(user);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        else if (string.IsNullOrEmpty(user.GoogleId))
        {
            // Existing user found by email but not yet linked to this Google account — link it.
            user.GoogleId = payload.Subject;
            _userRepository.Update(user);
        }

        var accessToken = _tokenService.GenerateAccessToken(user);
        var refreshToken = _tokenService.GenerateRefreshToken();
        var refreshHash = BCrypt.Net.BCrypt.HashPassword(refreshToken);

        var session = new UserSession
        {
            UserId = user.Id,
            RefreshTokenHash = refreshHash,
            IpAddress = request.IpAddress,
            ExpiresAt = DateTime.UtcNow.AddDays(7)
        };

        await _sessionRepository.AddAsync(session);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new AuthResponse(true, accessToken, refreshToken, user.Email, user.FullName, null, user.Id, user.KycStatus);
    }
}
