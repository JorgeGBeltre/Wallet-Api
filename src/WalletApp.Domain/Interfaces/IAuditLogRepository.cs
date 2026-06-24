using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using WalletApp.Domain.Entities;

namespace WalletApp.Domain.Interfaces
{
    public interface IAuditLogRepository : IRepository<AuditLog>
    {
        Task<IEnumerable<AuditLog>> GetByUserIdAsync(Guid userId);
    }
}
