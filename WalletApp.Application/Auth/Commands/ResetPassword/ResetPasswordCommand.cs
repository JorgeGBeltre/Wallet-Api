using MediatR;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.ResetPassword;

public sealed record ResetPasswordCommand(string Email, string Code, string NewPassword) : IRequest<Result>;
