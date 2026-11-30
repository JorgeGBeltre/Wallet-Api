using MediatR;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Wallets.Commands.RequestMnemonicOtp;

/// <summary>
/// Issues and delivers a one-time code (dedicated <see cref="OtpPurpose.MnemonicExport"/>
/// purpose) required before the user's real recovery mnemonic can be exported. Using a
/// distinct purpose from <see cref="OtpPurpose.TransactionConfirm"/> / login OTPs prevents a
/// code issued for one flow from being replayed to extract the wallet's master secret.
/// </summary>
public sealed record RequestMnemonicOtpCommand(Guid UserId) : IRequest<Result>;

internal sealed class RequestMnemonicOtpCommandHandler
    : IRequestHandler<RequestMnemonicOtpCommand, Result>
{
    private readonly IUserRepository _userRepository;
    private readonly IOtpService _otpService;
    private readonly IOtpNotificationService _otpNotificationService;

    public RequestMnemonicOtpCommandHandler(
        IUserRepository userRepository,
        IOtpService otpService,
        IOtpNotificationService otpNotificationService)
    {
        _userRepository = userRepository;
        _otpService = otpService;
        _otpNotificationService = otpNotificationService;
    }

    public async Task<Result> Handle(RequestMnemonicOtpCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId);
        if (user is null)
            return new Error("User.NotFound", "User not found.");

        var verifiedPhone = user.PhoneVerified && !string.IsNullOrWhiteSpace(user.Phone) ? user.Phone : null;
        var otp = await _otpService.GenerateOtpAsync(user.Id, OtpPurpose.MnemonicExport);
        await _otpNotificationService.SendOtpAsync(user.Email, verifiedPhone, otp, OtpPurpose.MnemonicExport);

        return Result.Success();
    }
}
