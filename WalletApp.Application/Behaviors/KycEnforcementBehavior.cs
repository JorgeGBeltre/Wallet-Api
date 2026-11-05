using MediatR;
using Microsoft.Extensions.Configuration;
using WalletApp.Application.Common;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Behaviors;

/// <summary>
/// MediatR pipeline behavior that blocks financial actions (commands implementing
/// <see cref="IKycRestrictedRequest"/>) unless the user's KYC status is APPROVED
/// (or KYC gating is explicitly disabled via Kyc:RequireForCryptoSend=false).
/// </summary>
public sealed class KycEnforcementBehavior<TRequest, TResponse>
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>, IKycRestrictedRequest
{
    private readonly IUserRepository _userRepository;
    private readonly IConfiguration? _configuration;

    public KycEnforcementBehavior(IUserRepository userRepository, IConfiguration? configuration = null)
    {
        _userRepository = userRepository;
        _configuration = configuration;
    }

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        if (string.Equals(_configuration?["Kyc:RequireForCryptoSend"], "false", StringComparison.OrdinalIgnoreCase))
            return await next();

        var user = await _userRepository.GetByIdAsync(request.UserId);

        if (user is null)
            return BuildFailure("Kyc.UserNotFound", "User not found.");

        var status = user.KycStatus?.ToUpperInvariant();
        if (status == "APPROVED" || status == "VERIFIED")
            return await next();

        var error = status switch
        {
            "REJECTED" => new Error("Kyc.Rejected", "KYC verification was rejected. Financial actions are blocked."),
            _ => new Error("Kyc.Pending", "KYC verification is pending. Complete verification to perform this action.")
        };

        return BuildFailure(error);
    }

    private static TResponse BuildFailure(string code, string description)
        => BuildFailure(new Error(code, description));

    private static TResponse BuildFailure(Error error)
    {
        if (typeof(TResponse) == typeof(Result))
            return (TResponse)(object)Result.Failure(error);

        if (typeof(TResponse).IsGenericType &&
            typeof(TResponse).GetGenericTypeDefinition() == typeof(Result<>))
        {
            var resultType = typeof(TResponse).GetGenericArguments()[0];
            var failureMethod = typeof(Result)
                .GetMethod(nameof(Result.Failure), 1, [typeof(Error)])!
                .MakeGenericMethod(resultType);

            return (TResponse)failureMethod.Invoke(null, [error])!;
        }

        throw new InvalidOperationException(
            "KycEnforcementBehavior can only be applied to requests returning Result or Result<T>.");
    }
}
