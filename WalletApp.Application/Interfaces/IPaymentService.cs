using System;
using System.Threading.Tasks;
using WalletApp.Domain.Entities;

namespace WalletApp.Application.Interfaces
{
    /// <summary>
    /// Records the lifecycle of external payment orders (e.g. PayPal top-ups) for reconciliation.
    /// </summary>
    public interface IPaymentService
    {
        /// <summary>Records a newly created provider order. No-op if the order id already exists.</summary>
        Task RecordOrderCreatedAsync(Guid userId, string provider, string orderId, decimal amount, string currency);

        /// <summary>Marks the order completed and stores the capture id. No-op if the order is unknown.</summary>
        Task RecordCaptureCompletedAsync(string orderId, string captureId);

        /// <summary>Marks the order failed with the provider issue/reason. No-op if the order is unknown.</summary>
        Task RecordCaptureFailedAsync(string orderId, string? reason);

        /// <summary>Retrieves a recorded payment by provider order id, or null if not found.</summary>
        Task<Payment?> GetByOrderIdAsync(string orderId);

        /// <summary>Retrieves a recorded payment by provider capture id (used for refund/reversal webhooks lacking custom_id).</summary>
        Task<Payment?> GetByCaptureIdAsync(string captureId) => Task.FromResult<Payment?>(null);
    }
}
