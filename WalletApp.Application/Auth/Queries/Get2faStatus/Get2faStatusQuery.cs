using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Queries.Get2faStatus;

public sealed record Get2faStatusQuery(Guid UserId) : IRequest<Result<TwoFactorStatusResponse>>;

public sealed class Get2faStatusQueryHandler : IRequestHandler<Get2faStatusQuery, Result<TwoFactorStatusResponse>>
{
    private readonly IUserRepository _userRepository;

    public Get2faStatusQueryHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    public async Task<Result<TwoFactorStatusResponse>> Handle(
        Get2faStatusQuery request,
        CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId);
        if (user is null)
            return new Error("User.NotFound", "User not found.");

        return new TwoFactorStatusResponse(user.TotpEnabled);
    }
}

