using MediatR;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.Register;

public sealed record RegisterUserCommand(
    string Email,
    string Password,
    string FullName,
    string Phone) : IRequest<Result<RegisterUserResponse>>;

public sealed record RegisterUserResponse(string Email, string FullName, string Message);
