using System.Threading;
using System.Threading.Tasks;
using WalletApp.Domain.Models;

namespace WalletApp.Domain.Interfaces;

/// <summary>
/// Provider-agnostic abstraction for payment gateways and processors (Stripe, Adyen, Cybersource, Fiserv, etc.).
/// Allows seamless switching between payment processors without architectural rewrites.
/// </summary>
public interface IPaymentProvider
{
    string ProviderName { get; }

    Task<PaymentTokenResult> TokenizeAsync(
        CardTokenizationRequest request,
        CancellationToken cancellationToken = default);

    Task<PaymentAuthorizationResult> AuthorizeAsync(
        PaymentAuthorizationRequest request,
        CancellationToken cancellationToken = default);

    Task<PaymentCaptureResult> CaptureAsync(
        PaymentCaptureRequest request,
        CancellationToken cancellationToken = default);

    Task<PaymentCancelResult> CancelAsync(
        string providerTransactionId,
        CancellationToken cancellationToken = default);

    Task<PaymentStatusResult?> GetPaymentAsync(
        string providerTransactionId,
        CancellationToken cancellationToken = default);
}
