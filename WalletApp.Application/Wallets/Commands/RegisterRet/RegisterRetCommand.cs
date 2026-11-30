using System.Text.RegularExpressions;
using MediatR;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Wallets.Commands.RegisterRet;

/// <summary>
/// Publishes the authenticated receiver's current rotating Entry Token (RET) so a
/// sender who scans it can resolve it back to this user for the next ~60 seconds.
/// </summary>
public sealed record RegisterRetCommand(Guid UserId, string Ret) : IRequest<Result>;

internal sealed partial class RegisterRetCommandHandler : IRequestHandler<RegisterRetCommand, Result>
{
    private readonly IRetRegistry _retRegistry;

    public RegisterRetCommandHandler(IRetRegistry retRegistry) => _retRegistry = retRegistry;

    public async Task<Result> Handle(RegisterRetCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(request.Ret) || !RetFormat().IsMatch(request.Ret))
            return new Error("Ret.InvalidFormat", "RET must be 64 hexadecimal characters.");

        var registered = await _retRegistry.TryRegisterAsync(request.Ret, request.UserId, cancellationToken);
        if (!registered)
            return new Error("Ret.Conflict", "This entry token is already registered.");

        return Result.Success();
    }

    [GeneratedRegex("^[0-9a-fA-F]{64}$")]
    private static partial Regex RetFormat();
}
