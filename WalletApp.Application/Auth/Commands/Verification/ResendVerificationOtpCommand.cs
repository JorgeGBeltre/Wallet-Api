using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.Verification;

public sealed record ResendVerificationOtpCommand(
    string? SessionToken,
    string? Email,
    string? Phone,
    string? Purpose = null, // "EMAIL", "PHONE" or auto-detected
    string? IpAddress = null) : IRequest<Result<SignupSessionResponse>>;
