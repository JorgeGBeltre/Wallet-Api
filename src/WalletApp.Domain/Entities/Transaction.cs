using System;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Primitives;

namespace WalletApp.Domain.Entities
{
    public class Transaction : Entity
    {
        public Transaction() : base(Guid.NewGuid()) { }

        public Guid? FromWalletId { get; set; }
        public virtual Wallet? FromWallet { get; set; }
        public string ToAddress { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public decimal? Fee { get; set; }
        public string? BlockchainTxHash { get; set; }
        public TransactionStatus Status { get; set; } = TransactionStatus.Pending;
        public string BlockchainNetwork { get; set; } = string.Empty;
        public int Confirmations { get; set; } = 0;
        public int RequiredConfirmations { get; set; } = 3;
        public DateTime? OtpVerifiedAt { get; set; }
        public string? MonCashReference { get; set; }
        public string? MonCashStatus { get; set; }
        public decimal? HtgAmount { get; set; }
        public decimal? ExchangeRate { get; set; }
        public string? Metadata { get; set; } // JSON metadata
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? ConfirmedAt { get; set; }
    }
}
