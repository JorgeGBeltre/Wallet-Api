using System.Threading;
using System.Threading.Tasks;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Infrastructure.Data;

/// <summary>
/// Unit of Work pattern implementation wrapping ApplicationDbContext.
/// </summary>
public class UnitOfWork : IUnitOfWork
{
    private readonly ApplicationDbContext _context;

    public UnitOfWork(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return await _context.SaveChangesAsync(cancellationToken);
    }
}
