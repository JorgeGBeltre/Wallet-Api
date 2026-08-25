using System.Threading;
using System.Threading.Tasks;
using WalletApp.Domain.Models;

namespace WalletApp.Domain.Interfaces;

/// <summary>
/// Domain service interface for PCI-compliant card tokenization.
/// Delegated to authorized payment tokenization providers.
/// </summary>
public interface ITokenizationService
{
    Task<PaymentTokenResult> TokenizeAsync(
        CardTokenizationRequest request,
        CancellationToken cancellationToken = default);
}
