using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.AcceptTerms;

public sealed record AcceptTermsCommand(
    string? SessionToken,
    string? Email,
    string TermsVersion = "1.0",
    string PrivacyPolicyVersion = "1.0",
    string? IpAddress = null) : IRequest<Result<SignupSessionResponse>>;
