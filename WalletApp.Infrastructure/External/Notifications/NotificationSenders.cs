using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Enums;

namespace WalletApp.Infrastructure.External.Notifications;

/// <summary>
/// Development email sender. Logs the message instead of sending it.
/// </summary>
public sealed class LoggingEmailSender : IEmailSender
{
    private readonly ILogger<LoggingEmailSender> _logger;
    public LoggingEmailSender(ILogger<LoggingEmailSender> logger) => _logger = logger;

    public Task SendAsync(string toEmail, string subject, string body)
    {
        _logger.LogInformation("EMAIL -> {To} | {Subject}", toEmail, subject);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Development SMS sender. Logs the message instead of sending it.
/// </summary>
public sealed class LoggingSmsSender : ISmsSender
{
    private readonly ILogger<LoggingSmsSender> _logger;
    public LoggingSmsSender(ILogger<LoggingSmsSender> logger) => _logger = logger;

    public Task SendAsync(string toPhone, string message)
    {
        _logger.LogInformation("SMS -> {To}", toPhone);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Composes the OTP message and dispatches it over email (when a real non-internal address exists)
/// and SMS (when a phone number is present).
/// </summary>
public sealed class OtpNotificationService : IOtpNotificationService
{
    private readonly IEmailSender _emailSender;
    private readonly ISmsSender _smsSender;
    private readonly ILogger<OtpNotificationService>? _logger;

    public OtpNotificationService(
        IEmailSender emailSender,
        ISmsSender smsSender,
        ILogger<OtpNotificationService>? logger = null)
    {
        _emailSender = emailSender;
        _smsSender = smsSender;
        _logger = logger;
    }

    public async Task SendOtpAsync(string? email, string? phone, string code, OtpPurpose purpose)
    {
        var reason = purpose switch
        {
            OtpPurpose.AccountActivation => "activate your account",
            OtpPurpose.PasswordReset => "reset your password",
            OtpPurpose.TransactionConfirm => "confirm your transaction",
            OtpPurpose.Login2fa => "complete sign-in",
            OtpPurpose.MnemonicExport => "export your recovery phrase",
            _ => "verify your identity"
        };

        var subject = "Your WalletApp verification code";
        var body = $"Your verification code to {reason} is {code}. It expires in 5 minutes.";

        int attempted = 0;
        int succeeded = 0;
        Exception? lastException = null;

        if (!string.IsNullOrWhiteSpace(email) &&
            !email.EndsWith("@walletapp.internal", StringComparison.OrdinalIgnoreCase))
        {
            attempted++;
            try
            {
                await _emailSender.SendAsync(email, subject, body);
                succeeded++;
            }
            catch (Exception ex)
            {
                lastException = ex;
                _logger?.LogWarning(ex, "Email OTP delivery failed for purpose {Purpose}", purpose);
            }
        }

        if (!string.IsNullOrWhiteSpace(phone))
        {
            attempted++;
            try
            {
                await _smsSender.SendAsync(phone, $"WalletApp code: {code} (valid 5 min)");
                succeeded++;
            }
            catch (Exception ex)
            {
                lastException = ex;
                _logger?.LogWarning(ex, "SMS OTP delivery failed for purpose {Purpose}", purpose);
            }
        }

        if (attempted > 0 && succeeded == 0 && lastException is not null)
        {
            throw lastException;
        }
    }
}
