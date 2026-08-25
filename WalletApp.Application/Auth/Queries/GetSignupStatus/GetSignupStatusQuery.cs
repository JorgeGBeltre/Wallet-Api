using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Queries.GetSignupStatus;

public sealed record GetSignupStatusQuery(
    string? SessionToken,
    string? Email,
    string? Phone) : IRequest<Result<SignupStatusResponse>>;
