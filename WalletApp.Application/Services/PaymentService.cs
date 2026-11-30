using System;
using System.Threading.Tasks;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Application.Services
{
    public class PaymentService : IPaymentService
    {
        private readonly IPaymentRepository _paymentRepository;

        public PaymentService(IPaymentRepository paymentRepository)
        {
            _paymentRepository = paymentRepository;
        }

        public async Task RecordOrderCreatedAsync(
            Guid userId, string provider, string orderId, decimal amount, string currency)
        {
            if (string.IsNullOrWhiteSpace(orderId))
                return;

            // Idempotent: a retried create with the same order id must not duplicate the row.
            if (await _paymentRepository.GetByOrderIdAsync(orderId) is not null)
                return;

            await _paymentRepository.AddAsync(new Payment
            {
                UserId = userId,
                Provider = provider,
                OrderId = orderId,
                Amount = amount,
                Currency = currency,
                Status = PaymentStatus.Created
            });
            await _paymentRepository.SaveChangesAsync();
        }

        public async Task RecordCaptureCompletedAsync(string orderId, string captureId)
        {
            var payment = await _paymentRepository.GetByOrderIdAsync(orderId);
            if (payment is null)
                return;

            payment.CaptureId = captureId;
            payment.Status = PaymentStatus.Completed;
            payment.FailureReason = null;
            _paymentRepository.Update(payment);
            await _paymentRepository.SaveChangesAsync();
        }

        public async Task RecordCaptureFailedAsync(string orderId, string? reason)
        {
            var payment = await _paymentRepository.GetByOrderIdAsync(orderId);
            if (payment is null || payment.Status == PaymentStatus.Completed)
                return;

            payment.Status = PaymentStatus.Failed;
            payment.FailureReason = reason;
            _paymentRepository.Update(payment);
            await _paymentRepository.SaveChangesAsync();
        }

        public async Task<Payment?> GetByOrderIdAsync(string orderId)
        {
            if (string.IsNullOrWhiteSpace(orderId))
                return null;

            return await _paymentRepository.GetByOrderIdAsync(orderId);
        }

        public async Task<Payment?> GetByCaptureIdAsync(string captureId)
        {
            if (string.IsNullOrWhiteSpace(captureId))
                return null;

            var trimmed = captureId.Trim();
            var matches = await _paymentRepository.FindAsync(p => p.CaptureId == trimmed);
            return System.Linq.Enumerable.FirstOrDefault(matches);
        }
    }
}
