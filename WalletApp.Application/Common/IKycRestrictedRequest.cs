namespace WalletApp.Application.Common;

/// <summary>
/// Marker for commands that perform financial actions and therefore require the
/// user's KYC to be approved. The <see cref="KycEnforcementBehavior{TRequest,TResponse}"/>
/// blocks these when KYC is pending or rejected.
/// </summary>
public interface IKycRestrictedRequest
{
    Guid UserId { get; }
}
