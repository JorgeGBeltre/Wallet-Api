using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Infrastructure.Data.Repositories;

public class PaymentMethodRepository : Repository<PaymentMethod>, IPaymentMethodRepository
{
    public PaymentMethodRepository(ApplicationDbContext context) : base(context)
    {
    }

    public async Task<IEnumerable<PaymentMethod>> GetByUserIdAsync(Guid userId)
    {
        return await _context.PaymentMethods
            .Where(m => m.UserId == userId && m.IsActive)
            .OrderByDescending(m => m.IsDefault)
            .ThenByDescending(m => m.CreatedAt)
            .ToListAsync();
    }

    public async Task<PaymentMethod?> GetDefaultAsync(Guid userId)
    {
        return await _context.PaymentMethods
            .FirstOrDefaultAsync(m => m.UserId == userId && m.IsDefault && m.IsActive);
    }

    public async Task<PaymentMethod?> GetByTokenAsync(string paymentToken)
    {
        return await _context.PaymentMethods
            .FirstOrDefaultAsync(m => m.PaymentToken == paymentToken && m.IsActive);
    }

    public async Task ClearDefaultAsync(Guid userId)
    {
        var defaultMethods = await _context.PaymentMethods
            .Where(m => m.UserId == userId && m.IsDefault)
            .ToListAsync();

        foreach (var method in defaultMethods)
        {
            method.IsDefault = false;
        }
    }
}
