using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.TwoFactor.Verify;

internal sealed class Verify2faCommandHandler
    : IRequestHandler<Verify2faCommand, Result<TwoFactorStatusResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly ITotpService _totpService;
    private readonly IUnitOfWork _unitOfWork;

    public Verify2faCommandHandler(
        IUserRepository userRepository,
        ITotpService totpService,
        IUnitOfWork unitOfWork)
    {
        _userRepository = userRepository;
        _totpService = totpService;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<TwoFactorStatusResponse>> Handle(
        Verify2faCommand request,
        CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId);
        if (user is null)
            return new Error("User.NotFound", "User not found.");

        if (string.IsNullOrEmpty(user.TotpSecret))
            return new Error("TwoFactor.NotInitialized", "Call enable before verifying a code.");

        if (!_totpService.VerifyCode(user.TotpSecret, request.Code))
            return new Error("TwoFactor.InvalidCode", "Invalid or expired authentication code.");

        user.TotpEnabled = true;
        user.UpdatedAt = DateTime.UtcNow;
        _userRepository.Update(user);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new TwoFactorStatusResponse(true);
    }
}
