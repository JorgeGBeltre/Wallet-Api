using System;
using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.TwoFactor.Enable;

/// <summary>Starts TOTP 2FA enrollment for the authenticated user: generates a new secret.
/// The user is NOT protected until they confirm a code via <c>Verify2faCommand</c>.</summary>
public sealed record Enable2faCommand(Guid UserId) : IRequest<Result<TwoFactorSetupResponse>>;
