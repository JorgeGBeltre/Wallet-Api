using MediatR;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.ForgotPassword;

public sealed record ForgotPasswordCommand(string Email) : IRequest<Result>;
