using System;
using System.Threading.Tasks;
using WalletApp.Domain.Enums;

namespace WalletApp.Domain.Interfaces
{
    public interface IOtpService
    {
        Task<string> GenerateOtpAsync(Guid userId, OtpPurpose purpose, string? ipAddress = null);
        Task<bool> VerifyOtpAsync(Guid userId, OtpPurpose purpose, string code);
    }
}
