using System;
using System.Collections.Generic;
using WalletApp.Domain.Primitives;

namespace WalletApp.Domain.Entities
{
    public class Wallet : AuditableEntity
    {
        public Wallet() : base(Guid.NewGuid()) { }

        public Guid UserId { get; set; }
        public virtual User User { get; set; } = null!;
        public string WalletName { get; set; } = "Wallet 01";
        public string PublicAddress { get; set; } = string.Empty;
        public string EncryptedPrivateKey { get; set; } = string.Empty;
        public string? KeyVaultKeyId { get; set; }
        public string BlockchainNetwork { get; set; } = string.Empty; // e.g. ETH_MAINNET, ETH_SEPOLIA, BTC_MAINNET
        public string DerivationPath { get; set; } = "m/44'/60'/0'/0/0";
        public bool IsPrimary { get; set; } = false;

        // Navigation properties
        public virtual ICollection<Transaction> Transactions { get; set; } = new List<Transaction>();
    }
}
