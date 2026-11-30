using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using WalletApp.Application.Common.Options;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Infrastructure.Security.Services
{
    public class AccountActivationService : IAccountActivationService
    {
        private readonly SignupOptions _options;

        public AccountActivationService(IOptions<SignupOptions> options)
        {
            _options = options.Value;
        }

        public bool CanActivateWallet(User user)
        {
            if (user == null ||
                user.IsDeleted ||
                string.Equals(user.AccountStatus, "DELETED", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(user.AccountStatus, "SUSPENDED", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            bool isInternalPhoneOnlyEmail = !string.IsNullOrWhiteSpace(user.Email) &&
                                            user.Email.EndsWith("@walletapp.internal", StringComparison.OrdinalIgnoreCase);

            if (isInternalPhoneOnlyEmail)
            {
                if (!user.PhoneVerified)
                    return false;
            }
            else
            {
                if (_options.RequireEmailVerification && !user.EmailVerified)
                    return false;

                if (_options.RequirePhoneVerification && !user.PhoneVerified)
                    return false;
            }

            if (_options.RequireTermsAcceptance && !user.TermsAccepted)
                return false;

            if (_options.RequireKyc && !string.Equals(user.KycStatus, "APPROVED", StringComparison.OrdinalIgnoreCase))
                return false;

            return true;
        }

        public string GetNextOnboardingStep(User user)
        {
            if (user == null)
                return "SignupStarted";

            bool isInternalPhoneOnlyEmail = !string.IsNullOrWhiteSpace(user.Email) &&
                                            user.Email.EndsWith("@walletapp.internal", StringComparison.OrdinalIgnoreCase);

            if (isInternalPhoneOnlyEmail)
            {
                if (!user.PhoneVerified)
                    return "PhoneVerification";
            }
            else
            {
                if (_options.RequireEmailVerification && !user.EmailVerified)
                    return "EmailVerification";

                if (_options.RequirePhoneVerification && !user.PhoneVerified)
                    return "PhoneVerification";
            }

            if (_options.RequireTermsAcceptance && !user.TermsAccepted)
                return "TermsAcceptance";

            if (_options.RequireKyc && !string.Equals(user.KycStatus, "APPROVED", StringComparison.OrdinalIgnoreCase))
                return "KycVerification";

            return "Completed";
        }

        public Task<bool> EvaluateAndActivateAsync(User user, CancellationToken ct = default)
        {
            if (!CanActivateWallet(user))
                return Task.FromResult(false);

            user.AccountStatus = "ACTIVE";
            user.IsActive = true;
            user.WalletActivated = true;
            user.WalletActivatedAt = DateTime.UtcNow;
            user.UpdatedAt = DateTime.UtcNow;

            return Task.FromResult(true);
        }
    }
}
