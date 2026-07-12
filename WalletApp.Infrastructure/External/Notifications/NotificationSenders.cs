using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Enums;

namespace WalletApp.Infrastructure.External.Notifications;

/// <summary>
/// Development email sender. Logs the message instead of sending it.
/// Replace registration with a SendGrid/SES-backed implementation in production.
/// </summary>
public sealed class LoggingEmailSender : IEmailSender
{
    private readonly ILogger<LoggingEmailSender> _logger;
    public LoggingEmailSender(ILogger<LoggingEmailSender> logger) => _logger = logger;

    public Task SendAsync(string toEmail, string subject, string body)
    {
        _logger.LogInformation("EMAIL -> {To} | {Subject} | {Body}", toEmail, subject, body);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Development SMS sender. Logs the message instead of sending it.
/// Replace registration with a Twilio/SNS-backed implementation in production.
/// </summary>
public sealed class LoggingSmsSender : ISmsSender
{
    private readonly ILogger<LoggingSmsSender> _logger;
    public LoggingSmsSender(ILogger<LoggingSmsSender> logger) => _logger = logger;

    public Task SendAsync(string toPhone, string message)
    {
        _logger.LogInformation("SMS -> {To} | {Message}", toPhone, message);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Composes the OTP message and dispatches it over email and (when available) SMS.
/// </summary>
public sealed class OtpNotificationService : IOtpNotificationService
{
    private readonly IEmailSender _emailSender;
    private readonly ISmsSender _smsSender;

    public OtpNotificationService(IEmailSender emailSender, ISmsSender smsSender)
    {
        _emailSender = emailSender;
        _smsSender = smsSender;
    }

    public async Task SendOtpAsync(string email, string? phone, string code, OtpPurpose purpose)
    {
        var reason = purpose switch
        {
            OtpPurpose.AccountActivation => "activate your account",
            OtpPurpose.PasswordReset => "reset your password",
            OtpPurpose.TransactionConfirm => "confirm your transaction",
            OtpPurpose.Login2fa => "complete sign-in",
            _ => "verify your identity"
        };

        var subject = "Your WalletApp verification code";
        var body = $"Your verification code to {reason} is {code}. It expires in 5 minutes.";

        await _emailSender.SendAsync(email, subject, body);

        if (!string.IsNullOrWhiteSpace(phone))
            await _smsSender.SendAsync(phone, $"WalletApp code: {code} (valid 5 min)");
    }
}
