using MediatR;
using WalletApp.Shared;
using WalletApp.Application.DTOs;

namespace WalletApp.Application.Auth.Commands.Register;

public sealed record RegisterUserCommand(
    string Email,
    string Password,
    string FullName,
    string? Phone = null,
    string? IpAddress = null) : IRequest<Result<AuthResponse>>;
