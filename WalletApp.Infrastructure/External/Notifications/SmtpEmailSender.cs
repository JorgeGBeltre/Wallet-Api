using System.Threading.Tasks;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using WalletApp.Application.Interfaces;

namespace WalletApp.Infrastructure.External.Notifications;

/// <summary>
/// Sends transactional email over SMTP using MailKit. Activated when an SMTP host is configured;
/// otherwise the app falls back to <see cref="LoggingEmailSender"/> for development.
/// </summary>
public sealed class SmtpEmailSender : IEmailSender
{
    private readonly EmailOptions _options;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(IOptions<EmailOptions> options, ILogger<SmtpEmailSender> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task SendAsync(string toEmail, string subject, string body)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_options.FromName, _options.FromAddress));
        message.To.Add(MailboxAddress.Parse(toEmail));
        message.Subject = subject;
        bool looksLikeHtml = !string.IsNullOrWhiteSpace(body) && body.Contains('<') && body.Contains('>');
        message.Body = new TextPart(looksLikeHtml ? "html" : "plain") { Text = body ?? string.Empty };

        var secureOptions = _options.UseStartTls
            ? SecureSocketOptions.StartTls
            : _options.Port == 465
                ? SecureSocketOptions.SslOnConnect
                : SecureSocketOptions.Auto;

        using var client = new SmtpClient();
        try
        {
            await client.ConnectAsync(_options.Host, _options.Port, secureOptions);

            if (!string.IsNullOrWhiteSpace(_options.Username))
                await client.AuthenticateAsync(_options.Username, _options.Password);

            await client.SendAsync(message);
            await client.DisconnectAsync(quit: true);

            _logger.LogInformation("Email sent to {To} (subject: {Subject})", toEmail, subject);
        }
        catch (System.Exception ex)
        {
            // Surface the failure so callers/logging can react; do not swallow silently.
            _logger.LogError(ex, "Failed to send email to {To} (subject: {Subject})", toEmail, subject);
            throw;
        }
    }
}
