using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.Activate;

internal sealed class ActivateAccountCommandHandler : IRequestHandler<ActivateAccountCommand, Result<AuthResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly IUserSessionRepository _sessionRepository;
    private readonly IOtpService _otpService;
    private readonly ITokenService _tokenService;
    private readonly IUnitOfWork _unitOfWork;

    public ActivateAccountCommandHandler(
        IUserRepository userRepository,
        IUserSessionRepository sessionRepository,
        IOtpService otpService,
        ITokenService tokenService,
        IUnitOfWork unitOfWork)
    {
        _userRepository = userRepository;
        _sessionRepository = sessionRepository;
        _otpService = otpService;
        _tokenService = tokenService;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<AuthResponse>> Handle(ActivateAccountCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByEmailAsync(request.Email);
        if (user is null)
            return new Error("User.NotFound", "User not found.");

        if (user.IsActive)
            return new Error("User.AlreadyActive", "Account is already active.");

        bool isValid = await _otpService.VerifyOtpAsync(user.Id, OtpPurpose.AccountActivation, request.Code);
        if (!isValid)
            return new Error("Otp.Invalid", "Invalid or expired activation OTP.");

        user.IsActive = true;
        user.UpdatedAt = DateTime.UtcNow;
        _userRepository.Update(user);

        var accessToken = _tokenService.GenerateAccessToken(user);
        var refreshToken = _tokenService.GenerateRefreshToken();
        var refreshHash = BCrypt.Net.BCrypt.HashPassword(refreshToken);

        var session = new UserSession
        {
            UserId = user.Id,
            RefreshTokenHash = refreshHash,
            ExpiresAt = DateTime.UtcNow.AddDays(7)
        };

        await _sessionRepository.AddAsync(session);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new AuthResponse(true, accessToken, refreshToken, user.Email, user.FullName, null, user.Id, user.KycStatus);
    }
}
