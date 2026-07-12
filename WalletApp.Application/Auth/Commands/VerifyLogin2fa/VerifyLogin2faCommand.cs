using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.VerifyLogin2fa;

/// <summary>
/// Completes a password login that was gated by TOTP 2FA (see <see cref="Login.LoginCommand"/>).
/// Re-verifies the password (never trust the code alone) and, on a valid TOTP code, issues
/// tokens and creates the user session exactly like a normal password login.
/// </summary>
public sealed record VerifyLogin2faCommand(string Email, string Password, string Code)
    : IRequest<Result<AuthResponse>>;
