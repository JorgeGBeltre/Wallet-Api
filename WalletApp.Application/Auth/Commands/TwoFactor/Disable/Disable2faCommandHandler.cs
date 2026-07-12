using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.TwoFactor.Disable;

internal sealed class Disable2faCommandHandler
    : IRequestHandler<Disable2faCommand, Result<TwoFactorStatusResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly ITotpService _totpService;
    private readonly IUnitOfWork _unitOfWork;

    public Disable2faCommandHandler(
        IUserRepository userRepository,
        ITotpService totpService,
        IUnitOfWork unitOfWork)
    {
        _userRepository = userRepository;
        _totpService = totpService;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<TwoFactorStatusResponse>> Handle(
        Disable2faCommand request,
        CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId);
        if (user is null)
            return new Error("User.NotFound", "User not found.");

        if (!user.TotpEnabled || string.IsNullOrEmpty(user.TotpSecret))
            return new Error("TwoFactor.NotEnabled", "Two-factor authentication is not enabled.");

        if (!_totpService.VerifyCode(user.TotpSecret, request.Code))
            return new Error("TwoFactor.InvalidCode", "Invalid or expired authentication code.");

        user.TotpEnabled = false;
        user.TotpSecret = null;
        user.UpdatedAt = DateTime.UtcNow;
        _userRepository.Update(user);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new TwoFactorStatusResponse(false);
    }
}
