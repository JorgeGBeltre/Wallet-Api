using MediatR;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.ForgotPassword;

internal sealed class ForgotPasswordCommandHandler : IRequestHandler<ForgotPasswordCommand, Result>
{
    private readonly IUserRepository _userRepository;
    private readonly IOtpService _otpService;

    public ForgotPasswordCommandHandler(IUserRepository userRepository, IOtpService otpService)
    {
        _userRepository = userRepository;
        _otpService = otpService;
    }

    public async Task<Result> Handle(ForgotPasswordCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByEmailAsync(request.Email);
        // Always return success to avoid user enumeration
        if (user is null)
            return Result.Success();

        var otp = await _otpService.GenerateOtpAsync(user.Id, OtpPurpose.PasswordReset);
        Console.WriteLine($"[SIMULATION] Password Reset OTP for {user.Email}: {otp}");

        return Result.Success();
    }
}
