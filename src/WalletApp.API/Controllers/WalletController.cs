using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using WalletApp.Application.Wallets.Commands.SendCrypto;
using WalletApp.Application.Wallets.Queries.GetBalance;
using WalletApp.Application.Wallets.Queries.GetWallets;

namespace WalletApp.API.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public sealed class WalletController : ControllerBase
{
    private readonly ISender _sender;

    public WalletController(ISender sender) => _sender = sender;

    private Guid CurrentUserId => Guid.Parse(User.FindFirstValue("sub")!);

    [HttpGet]
    public async Task<IActionResult> GetWallets(CancellationToken ct)
    {
        var result = await _sender.Send(new GetWalletsByUserQuery(CurrentUserId), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    [HttpGet("balance")]
    public async Task<IActionResult> GetBalance(CancellationToken ct)
    {
        var result = await _sender.Send(new GetWalletBalanceQuery(CurrentUserId), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    [HttpPost("send")]
    public async Task<IActionResult> SendCrypto([FromBody] SendCryptoRequest request, CancellationToken ct)
    {
        var result = await _sender.Send(new SendCryptoCommand(
            CurrentUserId,
            request.BlockchainNetwork,
            request.ToAddress,
            request.Amount,
            request.OtpCode), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }
}

public sealed record SendCryptoRequest(
    string BlockchainNetwork, string ToAddress, decimal Amount, string OtpCode);
