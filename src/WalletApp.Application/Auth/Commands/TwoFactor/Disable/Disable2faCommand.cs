using System;
using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.TwoFactor.Disable;

/// <summary>Disables TOTP 2FA for the authenticated user after validating a current code,
/// then clears the stored secret.</summary>
public sealed record Disable2faCommand(Guid UserId, string Code) : IRequest<Result<TwoFactorStatusResponse>>;
