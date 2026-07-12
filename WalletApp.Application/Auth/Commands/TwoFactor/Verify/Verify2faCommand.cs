using System;
using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.TwoFactor.Verify;

/// <summary>Confirms TOTP enrollment by validating a code generated from the pending secret.
/// On success, 2FA becomes active for the user.</summary>
public sealed record Verify2faCommand(Guid UserId, string Code) : IRequest<Result<TwoFactorStatusResponse>>;
