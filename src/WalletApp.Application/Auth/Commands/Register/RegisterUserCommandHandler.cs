using MediatR;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Events;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.Register;

internal sealed class RegisterUserCommandHandler
    : IRequestHandler<RegisterUserCommand, Result<RegisterUserResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly IArgon2Service _argon2Service;
    private readonly IOtpService _otpService;
    private readonly IOtpNotificationService _otpNotificationService;
    private readonly IWalletService _walletService;
    private readonly IUnitOfWork _unitOfWork;

    public RegisterUserCommandHandler(
        IUserRepository userRepository,
        IArgon2Service argon2Service,
        IOtpService otpService,
        IOtpNotificationService otpNotificationService,
        IWalletService walletService,
        IUnitOfWork unitOfWork)
    {
        _userRepository = userRepository;
        _argon2Service = argon2Service;
        _otpService = otpService;
        _otpNotificationService = otpNotificationService;
        _walletService = walletService;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<RegisterUserResponse>> Handle(
        RegisterUserCommand request,
        CancellationToken cancellationToken)
    {
        var existing = await _userRepository.GetByEmailAsync(request.Email);
        if (existing is not null)
            return new Error("User.AlreadyExists", "Email is already registered.");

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
            KycStatus = "PENDING",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        user.RaiseDomainEvent(UserRegisteredDomainEvent.Create(user.Id, user.Email, user.FullName));

        await _userRepository.AddAsync(user);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // Create HD wallets for new user
        await _walletService.CreateHdWalletsForUserAsync(user);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // Generate activation OTP
        var otp = await _otpService.GenerateOtpAsync(user.Id, OtpPurpose.AccountActivation);
        await _otpNotificationService.SendOtpAsync(user.Email, user.Phone, otp, OtpPurpose.AccountActivation);

        return new RegisterUserResponse(user.Email, user.FullName,
            "Registration successful. Check your email for the activation OTP.");
    }
}
