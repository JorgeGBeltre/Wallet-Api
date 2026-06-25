using System.Threading.Tasks;
using WalletApp.Domain.Enums;

namespace WalletApp.Application.Interfaces;

/// <summary>Sends transactional emails. Swap the implementation for SendGrid/SES in production.</summary>
public interface IEmailSender
{
    Task SendAsync(string toEmail, string subject, string body);
}

/// <summary>Sends transactional SMS. Swap the implementation for Twilio/SNS in production.</summary>
public interface ISmsSender
{
    Task SendAsync(string toPhone, string message);
}

/// <summary>Delivers OTP codes to the user over the available channels (email + SMS).</summary>
public interface IOtpNotificationService
{
    Task SendOtpAsync(string email, string? phone, string code, OtpPurpose purpose);
}
