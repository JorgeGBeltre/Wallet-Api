using System.Threading;
using System.Threading.Tasks;
using WalletApp.Domain.Interfaces;
using WalletApp.Domain.Models;

namespace WalletApp.Infrastructure.External;

/// <summary>
/// Domain tokenization service implementing ITokenizationService.
/// Delegates token creation to the registered IPaymentProvider.
/// </summary>
public class PaymentTokenizationService : ITokenizationService
{
    private readonly IPaymentProvider _paymentProvider;

    public PaymentTokenizationService(IPaymentProvider paymentProvider)
    {
        _paymentProvider = paymentProvider;
    }

    public Task<PaymentTokenResult> TokenizeAsync(CardTokenizationRequest request, CancellationToken cancellationToken = default)
    {
        return _paymentProvider.TokenizeAsync(request, cancellationToken);
    }
}
