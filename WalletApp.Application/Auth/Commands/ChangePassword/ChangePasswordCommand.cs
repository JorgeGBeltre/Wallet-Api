using System;
using MediatR;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.ChangePassword;

public sealed record ChangePasswordCommand(
    Guid UserId,
    string CurrentPassword,
    string NewPassword,
    string? IpAddress = null) : IRequest<Result>;
