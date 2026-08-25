using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.CompleteSignup;

public sealed record CompleteSignupCommand(
    string? SessionToken,
    string? Email,
    string? IpAddress = null) : IRequest<Result<AuthResponse>>;
