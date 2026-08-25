using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.Verification;

public sealed record SendVerificationOtpCommand(
    string? SessionToken,
    string? Email,
    string? Phone,
    string Purpose, // "EMAIL", "PHONE"
    string? IpAddress = null) : IRequest<Result<SignupSessionResponse>>;
