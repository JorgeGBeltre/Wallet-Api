using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.TwoFactor.Enable;

internal sealed class Enable2faCommandHandler
    : IRequestHandler<Enable2faCommand, Result<TwoFactorSetupResponse>>
{
    private const string Issuer = "WalletApp";

    private readonly IUserRepository _userRepository;
    private readonly ITotpService _totpService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IKeyVaultService? _keyVaultService;

    public Enable2faCommandHandler(
        IUserRepository userRepository,
        ITotpService totpService,
        IUnitOfWork unitOfWork,
        IKeyVaultService? keyVaultService = null)
    {
        _userRepository = userRepository;
        _totpService = totpService;
        _unitOfWork = unitOfWork;
        _keyVaultService = keyVaultService;
    }

    public async Task<Result<TwoFactorSetupResponse>> Handle(
        Enable2faCommand request,
        CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId);
        if (user is null)
            return new Error("User.NotFound", "User not found.");

        if (user.TotpEnabled)
            return new Error("TwoFactor.AlreadyEnabled", "Two-factor authentication is already enabled.");

        var secret = _totpService.GenerateSecret();
        var otpauthUri = _totpService.BuildOtpAuthUri(secret, user.Email, Issuer);

        // Secret is encrypted at rest when KeyVaultService is wired; TotpEnabled stays false until confirmed via Verify2faCommand.
        user.TotpSecret = await TotpSecretProtector.ProtectAsync(secret, _keyVaultService);
        user.UpdatedAt = DateTime.UtcNow;
        _userRepository.Update(user);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new TwoFactorSetupResponse(secret, otpauthUri);
    }
}
