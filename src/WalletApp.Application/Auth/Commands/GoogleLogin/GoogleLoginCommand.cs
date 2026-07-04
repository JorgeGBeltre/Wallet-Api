using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.GoogleLogin;

public sealed record GoogleLoginCommand(string IdToken, string IpAddress)
    : IRequest<Result<AuthResponse>>;
