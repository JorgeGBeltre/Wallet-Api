using MediatR;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Wallets.Commands.RequestTransactionOtp;

/// <summary>
/// Issues and delivers a one-time code the user must supply to confirm a crypto
/// transfer. Mirrors the OTP flow already used for password reset / login.
/// </summary>
public sealed record RequestTransactionOtpCommand(Guid UserId) : IRequest<Result>;

internal sealed class RequestTransactionOtpCommandHandler
    : IRequestHandler<RequestTransactionOtpCommand, Result>
{
    private readonly IUserRepository _userRepository;
    private readonly IOtpService _otpService;
    private readonly IOtpNotificationService _otpNotificationService;

    public RequestTransactionOtpCommandHandler(
        IUserRepository userRepository,
        IOtpService otpService,
        IOtpNotificationService otpNotificationService)
    {
        _userRepository = userRepository;
        _otpService = otpService;
        _otpNotificationService = otpNotificationService;
    }

    public async Task<Result> Handle(RequestTransactionOtpCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId);
        if (user is null)
            return new Error("User.NotFound", "User not found.");

        var verifiedPhone = user.PhoneVerified && !string.IsNullOrWhiteSpace(user.Phone) ? user.Phone : null;
        var otp = await _otpService.GenerateOtpAsync(user.Id, OtpPurpose.TransactionConfirm);
        await _otpNotificationService.SendOtpAsync(user.Email, verifiedPhone, otp, OtpPurpose.TransactionConfirm);

        return Result.Success();
    }
}
