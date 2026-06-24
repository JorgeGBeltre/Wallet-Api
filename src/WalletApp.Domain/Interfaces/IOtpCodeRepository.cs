using System;
using System.Threading.Tasks;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;

namespace WalletApp.Domain.Interfaces
{
    public interface IOtpCodeRepository : IRepository<OtpCode>
    {
        Task<OtpCode?> GetActiveOtpAsync(Guid userId, OtpPurpose purpose);
    }
}
