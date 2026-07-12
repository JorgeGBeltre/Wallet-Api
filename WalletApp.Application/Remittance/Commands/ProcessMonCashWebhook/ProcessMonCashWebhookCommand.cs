using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Remittance.Commands.ProcessMonCashWebhook;

/// <summary>
/// Settles a remittance transaction after MonCash notifies the webhook. Signature
/// verification happens upstream in the controller — this command only settles state.
/// </summary>
public sealed record ProcessMonCashWebhookCommand(MonCashWebhookPayload Payload) : IRequest<Result>;

internal sealed class ProcessMonCashWebhookCommandHandler
    : IRequestHandler<ProcessMonCashWebhookCommand, Result>
{
    private readonly IRemittanceService _remittanceService;

    public ProcessMonCashWebhookCommandHandler(IRemittanceService remittanceService)
    {
        _remittanceService = remittanceService;
    }

    public async Task<Result> Handle(ProcessMonCashWebhookCommand request, CancellationToken cancellationToken)
    {
        var payload = request.Payload;

        // An unresolvable reference is logged upstream as a graceful no-op — MonCash still
        // gets a 200 so it stops retrying a notification we can never match.
        var found = await _remittanceService.ProcessMonCashWebhookAsync(
            payload.OrderId, payload.TransactionId, payload.Status);

        if (!found)
            return new Error("Remittance.MonCashWebhook.NotFound", "No remittance transaction matched the MonCash reference.");

        return Result.Success();
    }
}
