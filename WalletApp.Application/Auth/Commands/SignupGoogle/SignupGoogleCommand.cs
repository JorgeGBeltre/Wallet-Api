using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.SignupGoogle;

public sealed record SignupGoogleCommand(
    string IdToken,
    string? IpAddress = null) : IRequest<Result<SignupSessionResponse>>;
