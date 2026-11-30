using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;

namespace WalletApp.Infrastructure.Data;

public sealed class IdempotencyStore : IIdempotencyStore
{
    private readonly ApplicationDbContext _dbContext;

    public IdempotencyStore(ApplicationDbContext dbContext) => _dbContext = dbContext;

    public async Task<IdempotentResponse?> TryGetAsync(string key, CancellationToken ct = default)
    {
        var cutoff = DateTime.UtcNow.AddHours(-24);
        var record = await _dbContext.IdempotencyRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Key == key && r.CreatedAt >= cutoff, ct);

        return record is null
            ? null
            : new IdempotentResponse(record.StatusCode, record.ContentType, record.ResponseBody, record.Endpoint);
    }

    public async Task<bool> TrySaveAsync(
        string key, string endpoint, int statusCode, string contentType, string body, CancellationToken ct = default)
    {
        _dbContext.IdempotencyRecords.Add(new IdempotencyRecord
        {
            Key = key,
            Endpoint = endpoint,
            StatusCode = statusCode,
            ContentType = contentType,
            ResponseBody = body,
            CreatedAt = DateTime.UtcNow
        });

        try
        {
            await _dbContext.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException)
        {
            // Unique key violation: another concurrent request already stored this key.
            return false;
        }
    }
}
