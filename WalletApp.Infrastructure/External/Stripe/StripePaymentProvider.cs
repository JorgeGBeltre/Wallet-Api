using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Stripe;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using WalletApp.Domain.Models;
using WalletApp.Infrastructure.Security;

namespace WalletApp.Infrastructure.External.Stripe;

public class StripePaymentProvider : IPaymentProvider
{
    private readonly IConfiguration _config;
    private readonly ILogger<StripePaymentProvider> _logger;
    private readonly bool _isConfigured;
    private readonly bool _isProduction;
    private readonly bool _allowSimulation;

    public string ProviderName => "Stripe";

    public StripePaymentProvider(
        IConfiguration config,
        ILogger<StripePaymentProvider> logger,
        IHostEnvironment? env = null)
    {
        _config = config;
        _logger = logger;
        var apiKey = config["Stripe:SecretKey"];
        _isConfigured = !string.IsNullOrWhiteSpace(apiKey) &&
                        !apiKey.Contains("placeholder", StringComparison.OrdinalIgnoreCase) &&
                        !apiKey.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase);

        _isProduction = env?.IsProduction() == true;
        _allowSimulation = env == null ||
                           env.IsDevelopment() ||
                           string.Equals(env.EnvironmentName, "Testing", StringComparison.OrdinalIgnoreCase);

        if (_isConfigured)
        {
            StripeConfiguration.ApiKey = apiKey;
        }
    }

    public async Task<PaymentTokenResult> TokenizeAsync(CardTokenizationRequest request, CancellationToken cancellationToken = default)
    {
        // If the client already tokenized directly with Stripe SDK/API (pm_... / tok_...), accept without touching raw PAN.
        if (!string.IsNullOrWhiteSpace(request.Pan) &&
            (request.Pan.StartsWith("pm_", StringComparison.Ordinal) || request.Pan.StartsWith("tok_", StringComparison.Ordinal)))
        {
            return new PaymentTokenResult(
                IsSuccess: true,
                PaymentToken: request.Pan,
                Provider: ProviderName,
                Brand: request.Scheme ?? "Card",
                Last4: "0000",
                ExpirationMonth: request.ExpirationMonth ?? "12",
                ExpirationYear: request.ExpirationYear ?? "2030",
                ProviderCustomerId: null,
                ProviderPaymentMethodId: request.Pan);
        }

        if (_isProduction)
        {
            _logger.LogWarning("Blocked raw card PAN server tokenization attempt in Production for user {UserId}", request.UserId);
            return new PaymentTokenResult(
                IsSuccess: false,
                PaymentToken: string.Empty,
                Provider: ProviderName,
                Brand: string.Empty,
                Last4: string.Empty,
                ExpirationMonth: string.Empty,
                ExpirationYear: string.Empty,
                ErrorCode: "raw_pan_forbidden_in_production",
                ErrorMessage: "Raw card PAN tokenization on the server is disabled in production. Tokenize directly on the client using the Stripe Publishable Key.");
        }

        var masked = CardDataMasker.MaskPan(request.Pan);
        _logger.LogInformation("Creating token for Card: {MaskedPan} with provider {Provider}", masked, ProviderName);

        if (!_isConfigured)
        {
            if (!_allowSimulation)
            {
                return new PaymentTokenResult(
                    IsSuccess: false,
                    PaymentToken: string.Empty,
                    Provider: ProviderName,
                    Brand: string.Empty,
                    Last4: string.Empty,
                    ExpirationMonth: string.Empty,
                    ExpirationYear: string.Empty,
                    ErrorCode: "stripe_not_configured",
                    ErrorMessage: "Stripe payment provider is not configured.");
            }

            // Sandbox fallback strictly for Development / Testing environments
            var simulatedToken = $"pm_sim_{Guid.NewGuid():N}";
            var brand = request.Scheme ?? "Visa";
            var last4 = !string.IsNullOrEmpty(request.Pan) && request.Pan.Length >= 4 ? request.Pan[^4..] : "4242";
            return new PaymentTokenResult(
                IsSuccess: true,
                PaymentToken: simulatedToken,
                Provider: ProviderName,
                Brand: brand,
                Last4: last4,
                ExpirationMonth: request.ExpirationMonth ?? "12",
                ExpirationYear: request.ExpirationYear ?? "2030",
                ProviderCustomerId: $"cus_sim_{request.UserId:N}",
                ProviderPaymentMethodId: simulatedToken);
        }

        try
        {
            var options = new PaymentMethodCreateOptions
            {
                Type = "card",
                Card = new PaymentMethodCardOptions
                {
                    Number = request.Pan,
                    ExpMonth = long.Parse(request.ExpirationMonth ?? "12"),
                    ExpYear = long.Parse(request.ExpirationYear ?? "2030")
                }
            };

            var service = new PaymentMethodService();
            var paymentMethod = await service.CreateAsync(options, cancellationToken: cancellationToken);

            return new PaymentTokenResult(
                IsSuccess: true,
                PaymentToken: paymentMethod.Id,
                Provider: ProviderName,
                Brand: paymentMethod.Card?.Brand ?? request.Scheme ?? "UNKNOWN",
                Last4: paymentMethod.Card?.Last4 ?? (request.Pan?.Length >= 4 ? request.Pan[^4..] : "0000"),
                ExpirationMonth: paymentMethod.Card?.ExpMonth.ToString("D2") ?? request.ExpirationMonth ?? "12",
                ExpirationYear: paymentMethod.Card?.ExpYear.ToString() ?? request.ExpirationYear ?? "2030",
                ProviderCustomerId: null,
                ProviderPaymentMethodId: paymentMethod.Id);
        }
        catch (StripeException ex)
        {
            _logger.LogError(ex, "Stripe tokenization error: {Error}", ex.Message);
            return new PaymentTokenResult(
                IsSuccess: false,
                PaymentToken: string.Empty,
                Provider: ProviderName,
                Brand: string.Empty,
                Last4: string.Empty,
                ExpirationMonth: string.Empty,
                ExpirationYear: string.Empty,
                ErrorCode: ex.StripeError?.Code ?? "stripe_error",
                ErrorMessage: ex.StripeError?.Message ?? ex.Message);
        }
    }

    public async Task<PaymentAuthorizationResult> AuthorizeAsync(PaymentAuthorizationRequest request, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Authorizing payment {TxRef}, Amount: {Amount} {Currency}", request.TransactionReference, request.Amount, request.Currency);

        if (!_isConfigured)
        {
            if (!_allowSimulation)
            {
                return new PaymentAuthorizationResult(
                    IsSuccess: false,
                    TransactionReference: request.TransactionReference,
                    ProviderTransactionId: null,
                    Amount: request.Amount,
                    Currency: request.Currency,
                    Status: PaymentTransactionStatus.AuthorizationFailed,
                    Provider: ProviderName,
                    ErrorCode: "stripe_not_configured",
                    ErrorMessage: "Stripe payment provider is not configured.");
            }

            var simulatedTxId = $"pi_sim_{Guid.NewGuid():N}";
            return new PaymentAuthorizationResult(
                IsSuccess: true,
                TransactionReference: request.TransactionReference,
                ProviderTransactionId: simulatedTxId,
                Amount: request.Amount,
                Currency: request.Currency,
                Status: PaymentTransactionStatus.Completed,
                Provider: ProviderName);
        }

        try
        {
            var amountCents = (long)Math.Round(request.Amount * 100);
            var options = new PaymentIntentCreateOptions
            {
                Amount = amountCents,
                Currency = request.Currency.ToLowerInvariant(),
                PaymentMethod = request.PaymentToken,
                Confirm = true,
                AutomaticPaymentMethods = new PaymentIntentAutomaticPaymentMethodsOptions
                {
                    Enabled = true,
                    AllowRedirects = "never"
                },
                Description = request.Description ?? $"Payment {request.TransactionReference}",
                Metadata = new Dictionary<string, string>
                {
                    { "UserId", request.UserId.ToString() },
                    { "TransactionReference", request.TransactionReference }
                }
            };

            var requestOptions = new RequestOptions();
            if (!string.IsNullOrWhiteSpace(request.IdempotencyKey))
            {
                requestOptions.IdempotencyKey = request.IdempotencyKey;
            }

            var service = new PaymentIntentService();
            var paymentIntent = await service.CreateAsync(options, requestOptions, cancellationToken);

            var isSuccess = paymentIntent.Status == "succeeded";
            var status = isSuccess ? PaymentTransactionStatus.Completed : PaymentTransactionStatus.Declined;

            return new PaymentAuthorizationResult(
                IsSuccess: isSuccess,
                TransactionReference: request.TransactionReference,
                ProviderTransactionId: paymentIntent.Id,
                Amount: request.Amount,
                Currency: request.Currency,
                Status: status,
                Provider: ProviderName,
                ErrorCode: paymentIntent.LastPaymentError?.Code,
                ErrorMessage: paymentIntent.LastPaymentError?.Message);
        }
        catch (StripeException ex)
        {
            _logger.LogError(ex, "Stripe authorization error: {Error}", ex.Message);
            return new PaymentAuthorizationResult(
                IsSuccess: false,
                TransactionReference: request.TransactionReference,
                ProviderTransactionId: null,
                Amount: request.Amount,
                Currency: request.Currency,
                Status: PaymentTransactionStatus.AuthorizationFailed,
                Provider: ProviderName,
                ErrorCode: ex.StripeError?.Code ?? "authorization_failed",
                ErrorMessage: ex.StripeError?.Message ?? ex.Message);
        }
    }

    public async Task<PaymentCaptureResult> CaptureAsync(PaymentCaptureRequest request, CancellationToken cancellationToken = default)
    {
        if (!_isConfigured)
        {
            if (!_allowSimulation)
            {
                return new PaymentCaptureResult(false, request.ProviderTransactionId, null, PaymentTransactionStatus.AuthorizationFailed, "Stripe payment provider is not configured.");
            }

            return new PaymentCaptureResult(true, request.ProviderTransactionId, $"cap_sim_{Guid.NewGuid():N}", PaymentTransactionStatus.Completed);
        }

        try
        {
            var service = new PaymentIntentService();
            var intent = await service.CaptureAsync(request.ProviderTransactionId, cancellationToken: cancellationToken);
            return new PaymentCaptureResult(intent.Status == "succeeded", intent.Id, intent.LatestChargeId, PaymentTransactionStatus.Completed);
        }
        catch (Exception ex)
        {
            return new PaymentCaptureResult(false, request.ProviderTransactionId, null, PaymentTransactionStatus.AuthorizationFailed, ex.Message);
        }
    }

    public async Task<PaymentCancelResult> CancelAsync(string providerTransactionId, CancellationToken cancellationToken = default)
    {
        if (!_isConfigured)
        {
            if (!_allowSimulation)
            {
                return new PaymentCancelResult(false, providerTransactionId, PaymentTransactionStatus.Failed, "Stripe payment provider is not configured.");
            }

            return new PaymentCancelResult(true, providerTransactionId, PaymentTransactionStatus.Cancelled);
        }

        try
        {
            var service = new PaymentIntentService();
            var intent = await service.CancelAsync(providerTransactionId, cancellationToken: cancellationToken);
            return new PaymentCancelResult(intent.Status == "canceled", intent.Id, PaymentTransactionStatus.Cancelled);
        }
        catch (Exception ex)
        {
            return new PaymentCancelResult(false, providerTransactionId, PaymentTransactionStatus.Failed, ex.Message);
        }
    }

    public async Task<PaymentStatusResult?> GetPaymentAsync(string providerTransactionId, CancellationToken cancellationToken = default)
    {
        if (!_isConfigured)
        {
            if (!_allowSimulation)
                return null;

            return new PaymentStatusResult(
                TransactionReference: providerTransactionId,
                ProviderTransactionId: providerTransactionId,
                Amount: 100m,
                Currency: "USD",
                Status: PaymentTransactionStatus.Completed,
                Provider: ProviderName,
                CreatedAt: DateTime.UtcNow);
        }

        try
        {
            var service = new PaymentIntentService();
            var intent = await service.GetAsync(providerTransactionId, cancellationToken: cancellationToken);
            return new PaymentStatusResult(
                TransactionReference: intent.Metadata.GetValueOrDefault("TransactionReference") ?? intent.Id,
                ProviderTransactionId: intent.Id,
                Amount: intent.Amount / 100m,
                Currency: intent.Currency.ToUpperInvariant(),
                Status: intent.Status == "succeeded" ? PaymentTransactionStatus.Completed : PaymentTransactionStatus.Created,
                Provider: ProviderName,
                CreatedAt: intent.Created);
        }
        catch
        {
            return null;
        }
    }
}
