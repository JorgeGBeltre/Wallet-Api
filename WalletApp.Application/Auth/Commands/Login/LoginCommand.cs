using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.Login;

public sealed record LoginCommand(string Email, string Password, string IpAddress)
    : IRequest<Result<AuthResponse>>;
