using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.SignupEmail;

public sealed record SignupEmailCommand(
    string Email,
    string Password,
    string FullName,
    string? Phone = null,
    string? IpAddress = null) : IRequest<Result<SignupSessionResponse>>;
