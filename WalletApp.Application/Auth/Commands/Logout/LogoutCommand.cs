using MediatR;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.Logout;

public sealed record LogoutCommand(string? RefreshToken = null, Guid? UserId = null) : IRequest<Result>;
