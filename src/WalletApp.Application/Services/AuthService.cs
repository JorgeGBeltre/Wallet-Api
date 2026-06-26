using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Events;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Application.Services;

/// <summary>
/// Legacy service — kept for backward compatibility with any remaining consumers.
/// Business logic is now handled by CQRS handlers in Auth/Commands and Auth/Queries.
/// </summary>
public class AuthService : IAuthService
{
    private readonly IUserRepository _userRepository;
    private readonly IUserSessionRepository _sessionRepository;
    private readonly IArgon2Service _argon2Service;
    private readonly IOtpService _otpService;
    private readonly IOtpNotificationService _otpNotificationService;
    private readonly ITokenService _tokenService;
    private readonly IWalletService _walletService;
    private readonly IUnitOfWork _unitOfWork;

    public AuthService(
        IUserRepository userRepository,
        IUserSessionRepository sessionRepository,
        IArgon2Service argon2Service,
        IOtpService otpService,
        IOtpNotificationService otpNotificationService,
        ITokenService tokenService,
        IWalletService walletService,
        IUnitOfWork unitOfWork)
    {
        _userRepository = userRepository;
        _sessionRepository = sessionRepository;
        _argon2Service = argon2Service;
        _otpService = otpService;
        _otpNotificationService = otpNotificationService;
        _tokenService = tokenService;
        _walletService = walletService;
        _unitOfWork = unitOfWork;
    }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request)
    {
        var existing = await _userRepository.GetByEmailAsync(request.Email);
        if (existing is not null)
            return new AuthResponse(false, null, null, null, null, "Email is already registered.");

        var salt = new byte[16];
        System.Security.Cryptography.RandomNumberGenerator.Fill(salt);
        var hash = _argon2Service.HashPassword(request.Password, salt);

        var user = new User
        {
            Email = request.Email.ToLowerInvariant(),
            Phone = request.Phone,
            FullName = request.FullName,
            PasswordHash = hash,
            PasswordSalt = salt,
            IsActive = false,
            KycStatus = "PENDING"
        };

        user.RaiseDomainEvent(UserRegisteredDomainEvent.Create(user.Id, user.Email, user.FullName));

        await _userRepository.AddAsync(user);
        await _unitOfWork.SaveChangesAsync();

        await _walletService.CreateHdWalletsForUserAsync(user);
        await _unitOfWork.SaveChangesAsync();

        var otp = await _otpService.GenerateOtpAsync(user.Id, Domain.Enums.OtpPurpose.AccountActivation);
        await _otpNotificationService.SendOtpAsync(user.Email, user.Phone, otp, Domain.Enums.OtpPurpose.AccountActivation);

        return new AuthResponse(true, null, null, user.Email, user.FullName, null, user.Id, user.KycStatus);
    }

    public async Task<AuthResponse> ActivateAsync(ActivateRequest request)
    {
        var user = await _userRepository.GetByEmailAsync(request.Email);
        if (user is null) return new AuthResponse(false, null, null, null, null, "User not found.");
        if (user.IsActive) return new AuthResponse(false, null, null, null, null, "Account is already active.");

        bool isValid = await _otpService.VerifyOtpAsync(user.Id, Domain.Enums.OtpPurpose.AccountActivation, request.Code);
        if (!isValid) return new AuthResponse(false, null, null, null, null, "Invalid or expired OTP.");

        user.IsActive = true;
        user.UpdatedAt = DateTime.UtcNow;
        _userRepository.Update(user);

        var token = _tokenService.GenerateAccessToken(user);
        var refreshToken = _tokenService.GenerateRefreshToken();
        var session = new UserSession
        {
            UserId = user.Id,
            RefreshTokenHash = BCrypt.Net.BCrypt.HashPassword(refreshToken),
            ExpiresAt = DateTime.UtcNow.AddDays(7)
        };

        await _sessionRepository.AddAsync(session);
        await _unitOfWork.SaveChangesAsync();

        return new AuthResponse(true, token, refreshToken, user.Email, user.FullName, null, user.Id, user.KycStatus);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, string ipAddress)
    {
        var user = await _userRepository.GetByEmailAsync(request.Email);
        if (user is null) return new AuthResponse(false, null, null, null, null, "Invalid credentials.");

        if (user.IsLocked && user.LockedUntil > DateTime.UtcNow)
            return new AuthResponse(false, null, null, null, null, $"Account locked until {user.LockedUntil:u}.");

        if (!_argon2Service.VerifyPassword(request.Password, user.PasswordHash, user.PasswordSalt))
        {
            user.FailedLoginAttempts++;
            if (user.FailedLoginAttempts >= 5) { user.IsLocked = true; user.LockedUntil = DateTime.UtcNow.AddMinutes(15); }
            _userRepository.Update(user);
            await _unitOfWork.SaveChangesAsync();
            return new AuthResponse(false, null, null, null, null, "Invalid credentials.");
        }

        if (!user.IsActive)
        {
            var otp = await _otpService.GenerateOtpAsync(user.Id, Domain.Enums.OtpPurpose.AccountActivation, ipAddress);
            await _otpNotificationService.SendOtpAsync(user.Email, user.Phone, otp, Domain.Enums.OtpPurpose.AccountActivation);
            return new AuthResponse(false, null, null, user.Email, user.FullName, "Account inactive. OTP sent.");
        }

        user.FailedLoginAttempts = 0;
        user.IsLocked = false;
        user.LockedUntil = null;
        user.LastLoginAt = DateTime.UtcNow;
        user.LastLoginIp = ipAddress;
        _userRepository.Update(user);

        var token = _tokenService.GenerateAccessToken(user);
        var refreshToken = _tokenService.GenerateRefreshToken();
        var session = new UserSession
        {
            UserId = user.Id,
            RefreshTokenHash = BCrypt.Net.BCrypt.HashPassword(refreshToken),
            IpAddress = ipAddress,
            ExpiresAt = DateTime.UtcNow.AddDays(7)
        };
        await _sessionRepository.AddAsync(session);
        await _unitOfWork.SaveChangesAsync();

        return new AuthResponse(true, token, refreshToken, user.Email, user.FullName, null, user.Id, user.KycStatus);
    }

    public async Task<AuthResponse> GoogleLoginAsync(GoogleLoginRequest request, string ipAddress)
    {
        try
        {
            var payload = await Google.Apis.Auth.GoogleJsonWebSignature.ValidateAsync(request.IdToken);
            if (payload is null) return new AuthResponse(false, null, null, null, null, "Invalid Google Token.");

            var user = await _userRepository.GetByGoogleIdAsync(payload.Subject)
                       ?? await _userRepository.GetByEmailAsync(payload.Email);

            if (user is null)
            {
                var salt = new byte[16];
                System.Security.Cryptography.RandomNumberGenerator.Fill(salt);
                user = new User
                {
                    Email = payload.Email.ToLowerInvariant(),
                    FullName = payload.Name,
                    GoogleId = payload.Subject,
                    PasswordHash = _argon2Service.HashPassword(Guid.NewGuid().ToString(), salt),
                    PasswordSalt = salt,
                    IsActive = true,
                    KycStatus = "PENDING"
                };

                user.RaiseDomainEvent(UserRegisteredDomainEvent.Create(user.Id, user.Email, user.FullName));

                await _userRepository.AddAsync(user);
                await _unitOfWork.SaveChangesAsync();
                await _walletService.CreateHdWalletsForUserAsync(user);
                await _unitOfWork.SaveChangesAsync();
            }

            var token = _tokenService.GenerateAccessToken(user);
            var refreshToken = _tokenService.GenerateRefreshToken();
            var session = new UserSession
            {
                UserId = user.Id,
                RefreshTokenHash = BCrypt.Net.BCrypt.HashPassword(refreshToken),
                IpAddress = ipAddress,
                ExpiresAt = DateTime.UtcNow.AddDays(7)
            };
            await _sessionRepository.AddAsync(session);
            await _unitOfWork.SaveChangesAsync();

            return new AuthResponse(true, token, refreshToken, user.Email, user.FullName, null, user.Id, user.KycStatus);
        }
        catch (Exception ex)
        {
            return new AuthResponse(false, null, null, null, null, $"Google auth failed: {ex.Message}");
        }
    }

    public async Task<bool> ForgotPasswordAsync(ForgotPasswordRequest request)
    {
        var user = await _userRepository.GetByEmailAsync(request.Email);
        if (user is null) return false;
        var otp = await _otpService.GenerateOtpAsync(user.Id, Domain.Enums.OtpPurpose.PasswordReset);
        await _otpNotificationService.SendOtpAsync(user.Email, user.Phone, otp, Domain.Enums.OtpPurpose.PasswordReset);
        return true;
    }

    public async Task<bool> ResetPasswordAsync(ResetPasswordRequest request)
    {
        var user = await _userRepository.GetByEmailAsync(request.Email);
        if (user is null) return false;

        bool isValid = await _otpService.VerifyOtpAsync(user.Id, Domain.Enums.OtpPurpose.PasswordReset, request.Code);
        if (!isValid) return false;

        var salt = new byte[16];
        System.Security.Cryptography.RandomNumberGenerator.Fill(salt);
        user.PasswordHash = _argon2Service.HashPassword(request.NewPassword, salt);
        user.PasswordSalt = salt;
        user.UpdatedAt = DateTime.UtcNow;
        _userRepository.Update(user);
        await _unitOfWork.SaveChangesAsync();
        return true;
    }

    public async Task<AuthResponse> RefreshTokenAsync(RefreshTokenRequest request)
    {
        try
        {
            var principal = _tokenService.GetPrincipalFromExpiredToken(request.AccessToken);
            if (principal is null) return new AuthResponse(false, null, null, null, null, "Invalid token.");

            var userIdClaim = principal.FindFirst("sub");
            if (userIdClaim is null || !Guid.TryParse(userIdClaim.Value, out var userId))
                return new AuthResponse(false, null, null, null, null, "Invalid token claims.");

            var user = await _userRepository.GetByIdAsync(userId);
            if (user is null) return new AuthResponse(false, null, null, null, null, "User not found.");

            var sessions = await _sessionRepository.FindAsync(s => s.UserId == userId && s.IsActive && s.ExpiresAt > DateTime.UtcNow);
            UserSession? matching = null;
            foreach (var s in sessions)
                if (BCrypt.Net.BCrypt.Verify(request.RefreshToken, s.RefreshTokenHash)) { matching = s; break; }

            if (matching is null) return new AuthResponse(false, null, null, null, null, "Invalid refresh token.");

            matching.IsActive = false;
            _sessionRepository.Update(matching);

            var newToken = _tokenService.GenerateAccessToken(user);
            var newRefresh = _tokenService.GenerateRefreshToken();
            await _sessionRepository.AddAsync(new UserSession
            {
                UserId = user.Id,
                RefreshTokenHash = BCrypt.Net.BCrypt.HashPassword(newRefresh),
                IpAddress = matching.IpAddress,
                ExpiresAt = DateTime.UtcNow.AddDays(7)
            });
            await _unitOfWork.SaveChangesAsync();

            return new AuthResponse(true, newToken, newRefresh, user.Email, user.FullName, null, user.Id, user.KycStatus);
        }
        catch (Exception ex)
        {
            return new AuthResponse(false, null, null, null, null, $"Refresh failed: {ex.Message}");
        }
    }

    public async Task<bool> LogoutAsync(string refreshToken)
    {
        var sessions = await _sessionRepository.FindAsync(s => s.IsActive && s.ExpiresAt > DateTime.UtcNow);
        foreach (var s in sessions)
        {
            if (BCrypt.Net.BCrypt.Verify(refreshToken, s.RefreshTokenHash))
            {
                s.IsActive = false;
                _sessionRepository.Update(s);
                await _unitOfWork.SaveChangesAsync();
                return true;
            }
        }
        return false;
    }
}
