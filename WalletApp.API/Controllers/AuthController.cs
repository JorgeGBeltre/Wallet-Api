using System;
using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WalletApp.Application.Interfaces;
using WalletApp.Application.Auth.Commands.AcceptTerms;
using WalletApp.Application.Auth.Commands.Activate;
using WalletApp.Application.Auth.Commands.ChangePassword;
using WalletApp.Application.Auth.Commands.CompleteSignup;
using WalletApp.Application.Auth.Commands.DeleteAccount;
using WalletApp.Application.Auth.Commands.ForgotPassword;
using WalletApp.Application.Auth.Commands.GoogleLogin;
using WalletApp.Application.Auth.Commands.Login;
using WalletApp.Application.Auth.Commands.Logout;
using WalletApp.Application.Auth.Commands.RefreshToken;
using WalletApp.Application.Auth.Commands.Register;
using WalletApp.Application.Auth.Commands.ResetPassword;
using WalletApp.Application.Auth.Commands.SignupEmail;
using WalletApp.Application.Auth.Commands.SignupGoogle;
using WalletApp.Application.Auth.Commands.SignupPhone;
using WalletApp.Application.Auth.Commands.TwoFactor.Disable;
using WalletApp.Application.Auth.Commands.TwoFactor.Enable;
using WalletApp.Application.Auth.Commands.TwoFactor.Verify;
using WalletApp.Application.Auth.Commands.Verification;
using WalletApp.Application.Auth.Commands.VerifyLogin2fa;
using WalletApp.Application.Auth.Queries.Get2faStatus;
using WalletApp.Application.Auth.Queries.GetSignupStatus;
using WalletApp.Application.DTOs;

namespace WalletApp.API.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
[EnableRateLimiting("auth")]
public sealed class AuthController : ControllerBase
{
    private readonly ISender _sender;
    private readonly ITokenBlacklist _tokenBlacklist;

    public AuthController(ISender sender, ITokenBlacklist tokenBlacklist)
    {
        _sender = sender;
        _tokenBlacklist = tokenBlacklist;
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterUserCommand command, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
        var result = await _sender.Send(command with { IpAddress = ip }, ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    [HttpPost("signup/email")]
    public async Task<IActionResult> SignupEmail([FromBody] SignupEmailRequest request, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
        var result = await _sender.Send(new SignupEmailCommand(request.Email, request.Password, request.FullName, request.Phone, ip), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    [HttpPost("signup/phone")]
    public async Task<IActionResult> SignupPhone([FromBody] SignupPhoneRequest request, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
        var result = await _sender.Send(new SignupPhoneCommand(request.Phone, request.FullName, request.Email, ip), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    [HttpPost("signup/google")]
    public async Task<IActionResult> SignupGoogle([FromBody] SignupGoogleRequest request, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
        var result = await _sender.Send(new SignupGoogleCommand(request.IdToken, ip), ct);
        return result.IsSuccess ? Ok(result.Value) : Unauthorized(result.Error);
    }

    [HttpPost("verification/email/send")]
    public async Task<IActionResult> SendEmailVerification([FromBody] SendVerificationOtpRequest request, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
        var result = await _sender.Send(new SendVerificationOtpCommand(request.SessionToken, request.Email, request.Phone, "EMAIL", ip), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    [HttpPost("verification/email/verify")]
    public async Task<IActionResult> VerifyEmail([FromBody] VerifyVerificationOtpRequest request, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
        var result = await _sender.Send(new VerifyVerificationOtpCommand(request.SessionToken, request.Email, request.Phone, "EMAIL", request.Code, ip), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    [HttpPost("verification/phone/send")]
    public async Task<IActionResult> SendPhoneVerification([FromBody] SendVerificationOtpRequest request, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
        var result = await _sender.Send(new SendVerificationOtpCommand(request.SessionToken, request.Email, request.Phone, "PHONE", ip), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    [HttpPost("verification/phone/verify")]
    public async Task<IActionResult> VerifyPhone([FromBody] VerifyVerificationOtpRequest request, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
        var result = await _sender.Send(new VerifyVerificationOtpCommand(request.SessionToken, request.Email, request.Phone, "PHONE", request.Code, ip), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    [HttpPost("verification/resend")]
    public async Task<IActionResult> ResendVerification([FromBody] SendVerificationOtpRequest request, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
        var result = await _sender.Send(new ResendVerificationOtpCommand(request.SessionToken, request.Email, request.Phone, request.Purpose, ip), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    [HttpGet("signup/status")]
    public async Task<IActionResult> GetSignupStatus(
        [FromQuery] string? sessionToken,
        [FromQuery] string? email,
        [FromQuery] string? phone,
        CancellationToken ct)
    {
        var result = await _sender.Send(new GetSignupStatusQuery(sessionToken, email, phone), ct);
        return result.IsSuccess ? Ok(result.Value) : NotFound(result.Error);
    }

    [HttpPost("signup/accept-terms")]
    public async Task<IActionResult> AcceptTerms([FromBody] AcceptTermsRequest request, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
        var result = await _sender.Send(new AcceptTermsCommand(request.SessionToken, request.Email, request.TermsVersion, request.PrivacyPolicyVersion, ip), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    [HttpPost("signup/complete")]
    public async Task<IActionResult> CompleteSignup([FromBody] CompleteSignupRequest request, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
        var result = await _sender.Send(new CompleteSignupCommand(request.SessionToken, request.Email, ip), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    [HttpPost("activate")]
    public async Task<IActionResult> Activate([FromBody] ActivateAccountCommand command, CancellationToken ct)
    {
        var result = await _sender.Send(command, ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
        var result = await _sender.Send(new LoginCommand(request.Email, request.Password, ip), ct);
        return result.IsSuccess ? Ok(result.Value) : Unauthorized(result.Error);
    }

    /// <summary>
    /// Completes a password login gated by TOTP 2FA (see <see cref="Login"/>): re-verifies the
    /// password and, on a valid authenticator code, issues tokens exactly like a normal login.
    /// Anonymous because the caller is not yet authenticated at this point in the flow.
    /// </summary>
    [HttpPost("login/verify-2fa")]
    [AllowAnonymous]
    public async Task<IActionResult> VerifyLogin2fa([FromBody] VerifyLogin2faRequest request, CancellationToken ct)
    {
        var result = await _sender.Send(new VerifyLogin2faCommand(request.Email, request.Password, request.Code), ct);
        return result.IsSuccess ? Ok(result.Value) : Unauthorized(result.Error);
    }

    [HttpPost("google")]
    public async Task<IActionResult> Google([FromBody] GoogleLoginRequest request, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
        var result = await _sender.Send(new GoogleLoginCommand(request.IdToken, ip), ct);
        return result.IsSuccess ? Ok(result.Value) : Unauthorized(result.Error);
    }

    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordCommand command, CancellationToken ct)
    {
        var result = await _sender.Send(command, ct);
        return result.IsSuccess ? Ok(new { Message = "If the email exists, an OTP has been sent." }) : BadRequest(result.Error);
    }

    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordCommand command, CancellationToken ct)
    {
        var result = await _sender.Send(command, ct);
        return result.IsSuccess ? Ok(new { Message = "Password reset successfully." }) : BadRequest(result.Error);
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> RefreshToken([FromBody] RefreshTokenCommand command, CancellationToken ct)
    {
        var result = await _sender.Send(command, ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout([FromBody] LogoutCommand? command, CancellationToken ct)
    {
        if (command is not null && !string.IsNullOrWhiteSpace(command.RefreshToken))
        {
            var commandWithUser = command with { UserId = CurrentUserId };
            await _sender.Send(commandWithUser, ct);
        }

        // Revoke the access token presented on this request for the rest of its lifetime, so it
        // cannot be reused after logout. jti/exp come from the validated token, not the body.
        var jti = User.FindFirstValue("jti");
        if (!string.IsNullOrEmpty(jti) && long.TryParse(User.FindFirstValue("exp"), out var expUnix))
        {
            var ttl = DateTimeOffset.FromUnixTimeSeconds(expUnix) - DateTimeOffset.UtcNow;
            if (ttl > TimeSpan.Zero)
                await _tokenBlacklist.BlacklistAsync(jti, ttl, ct);
        }

        return Ok(new { Message = "Logged out successfully." });
    }

    private Guid CurrentUserId => Guid.Parse(User.FindFirstValue("sub")!);

    /// <summary>Returns whether TOTP 2FA is currently active for the authenticated user.</summary>
    [HttpGet("2fa/status")]
    [Authorize]
    public async Task<IActionResult> Get2faStatus(CancellationToken ct)
    {
        var result = await _sender.Send(new Get2faStatusQuery(CurrentUserId), ct);
        return result.IsSuccess ? Ok(result.Value) : NotFound(result.Error);
    }

    /// <summary>
    /// Starts TOTP 2FA enrollment: generates a new secret and returns it (plus an
    /// otpauth:// URI for QR-code rendering). 2FA is NOT active until confirmed via <c>/2fa/verify</c>.
    /// </summary>
    [HttpPost("2fa/enable")]
    [Authorize]
    public async Task<IActionResult> Enable2fa(CancellationToken ct)
    {
        var result = await _sender.Send(new Enable2faCommand(CurrentUserId), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    /// <summary>Confirms 2FA enrollment with a code from the authenticator app; activates 2FA on success.</summary>
    [HttpPost("2fa/verify")]
    [Authorize]
    public async Task<IActionResult> Verify2fa([FromBody] TwoFactorCodeRequest request, CancellationToken ct)
    {
        var result = await _sender.Send(new Verify2faCommand(CurrentUserId, request.Code), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    /// <summary>Disables 2FA after validating a current authenticator code, clearing the stored secret.</summary>
    [HttpPost("2fa/disable")]
    [Authorize]
    public async Task<IActionResult> Disable2fa([FromBody] TwoFactorCodeRequest request, CancellationToken ct)
    {
        var result = await _sender.Send(new Disable2faCommand(CurrentUserId, request.Code), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    /// <summary>
    /// Changes the password for the authenticated user and revokes all active sessions.
    /// </summary>
    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
        var result = await _sender.Send(new ChangePasswordCommand(CurrentUserId, request.CurrentPassword, request.NewPassword, ip), ct);
        if (!result.IsSuccess)
            return BadRequest(result.Error);

        var jti = User.FindFirstValue("jti");
        if (!string.IsNullOrEmpty(jti) && long.TryParse(User.FindFirstValue("exp"), out var expUnix))
        {
            var ttl = DateTimeOffset.FromUnixTimeSeconds(expUnix) - DateTimeOffset.UtcNow;
            if (ttl > TimeSpan.Zero)
                await _tokenBlacklist.BlacklistAsync(jti, ttl, ct);
        }

        return Ok(new { Message = "Password changed successfully. All sessions have been revoked." });
    }

    /// <summary>
    /// Sends a dedicated single-use OTP to the authenticated user's verified email/phone to authorize account deletion
    /// (particularly for Google/Phone accounts that do not have a user-chosen password).
    /// </summary>
    [HttpPost("account/request-delete-otp")]
    [Authorize]
    public async Task<IActionResult> RequestDeleteAccountOtp(CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
        var result = await _sender.Send(new RequestAccountDeletionOtpCommand(CurrentUserId, ip), ct);
        return result.IsSuccess ? Ok(new { Message = "Deletion verification code sent." }) : BadRequest(result.Error);
    }

    /// <summary>
    /// Permanently deletes the authenticated user's account, revokes all sessions/tokens,
    /// deactivates stored payment cards, and anonymizes PII while preserving audit/ledger integrity.
    /// </summary>
    [HttpPost("account/delete")]
    [Authorize]
    public Task<IActionResult> DeleteAccountPost([FromBody] DeleteAccountRequest? request, CancellationToken ct)
        => ExecuteDeleteAccountAsync(request, ct);

    [HttpDelete("account")]
    [Authorize]
    public Task<IActionResult> DeleteAccount([FromBody] DeleteAccountRequest? request, CancellationToken ct)
        => ExecuteDeleteAccountAsync(request, ct);

    private async Task<IActionResult> ExecuteDeleteAccountAsync(DeleteAccountRequest? request, CancellationToken ct)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
        var result = await _sender.Send(new DeleteAccountCommand(
            CurrentUserId,
            request?.Password,
            request?.GoogleIdToken,
            request?.Confirmation,
            ip,
            request?.OtpCode), ct);

        if (!result.IsSuccess)
            return BadRequest(result.Error);

        var jti = User.FindFirstValue("jti");
        if (!string.IsNullOrEmpty(jti) && long.TryParse(User.FindFirstValue("exp"), out var expUnix))
        {
            var ttl = DateTimeOffset.FromUnixTimeSeconds(expUnix) - DateTimeOffset.UtcNow;
            if (ttl > TimeSpan.Zero)
                await _tokenBlacklist.BlacklistAsync(jti, ttl, ct);
        }

        return Ok(new { Message = "Account deleted permanently." });
    }
}

/// <summary>Simple DTO for the login endpoint — IP is injected server-side.</summary>
public sealed record LoginRequest(string Email, string Password);

/// <summary>Body for the 2FA verify/disable endpoints.</summary>
public sealed record TwoFactorCodeRequest(string Code);

/// <summary>Body for completing a TOTP-gated password login.</summary>
public sealed record VerifyLogin2faRequest(string Email, string Password, string Code);

/// <summary>Body for changing an authenticated user's password.</summary>
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

/// <summary>Body for permanently deleting the authenticated user's account.</summary>
public sealed record DeleteAccountRequest(
    string? Password = null,
    string? GoogleIdToken = null,
    string? Confirmation = null,
    string? OtpCode = null);

