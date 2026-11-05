using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Infrastructure.Data.Repositories
{
    public class CardRepository : Repository<Card>, ICardRepository
    {
        public CardRepository(ApplicationDbContext context) : base(context)
        {
        }

        public async Task<IEnumerable<Card>> GetByUserIdAsync(Guid userId)
        {
            return await _context.Cards
                .Where(c => c.UserId == userId && c.IsActive)
                .OrderByDescending(c => c.IsDefault)
                .ThenByDescending(c => c.CreatedAt)
                .ToListAsync();
        }

        public async Task<Card?> GetDefaultCardAsync(Guid userId)
        {
            return await _context.Cards
                .FirstOrDefaultAsync(c => c.UserId == userId && c.IsDefault && c.IsActive);
        }

        public async Task<Card?> GetByTokenAsync(string cardToken)
        {
            if (string.IsNullOrWhiteSpace(cardToken))
                return null;

            return await _context.Cards
                .FirstOrDefaultAsync(c => c.CardToken == cardToken && c.IsActive);
        }

        public async Task ClearDefaultAsync(Guid userId)
        {
            var defaultCards = await _context.Cards
                .Where(c => c.UserId == userId && c.IsDefault)
                .ToListAsync();

            foreach (var card in defaultCards)
                card.IsDefault = false;

            // SaveChanges will be called by the service
        }
    }
}
