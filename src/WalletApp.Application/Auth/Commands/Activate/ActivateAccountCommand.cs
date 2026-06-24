using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.Activate;

public sealed record ActivateAccountCommand(string Email, string Code) : IRequest<Result<AuthResponse>>;
