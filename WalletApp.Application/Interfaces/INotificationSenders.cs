using System.Threading;
using System.Threading.Tasks;
using WalletApp.Domain.Enums;

namespace WalletApp.Application.Interfaces;

/// <summary>Sends transactional emails. Swap the implementation for SendGrid/SES in production.</summary>
public interface IEmailSender
{
    Task SendAsync(string toEmail, string subject, string body);
}

/// <summary>Sends transactional SMS (Twilio in production; LoggingSmsSender in local dev).</summary>
public interface ISmsSender
{
    Task SendAsync(string toPhone, string message);
}

/// <summary>Delivers OTP codes to the user over the available channels (email + SMS).</summary>
public interface IOtpNotificationService
{
    Task SendOtpAsync(string? email, string? phone, string code, OtpPurpose purpose);
}

/// <summary>Validates Firebase Authentication ID tokens issued after client-side Phone SMS verification.</summary>
public interface IFirebasePhoneTokenValidator
{
    Task<string?> ValidatePhoneAsync(string firebaseIdToken, CancellationToken ct = default);
}
