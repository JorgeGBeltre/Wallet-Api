using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.SignupPhone;

public sealed record SignupPhoneCommand(
    string Phone,
    string? FullName = null,
    string? Email = null,
    string? IpAddress = null) : IRequest<Result<SignupSessionResponse>>;
