using System.Threading;
using System.Threading.Tasks;
using WalletApp.Domain.Entities;

namespace WalletApp.Domain.Interfaces
{
    public interface IAccountActivationService
    {
        bool CanActivateWallet(User user);
        string GetNextOnboardingStep(User user);
        Task<bool> EvaluateAndActivateAsync(User user, CancellationToken ct = default);
    }
}
