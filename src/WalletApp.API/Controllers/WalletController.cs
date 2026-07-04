using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;
using WalletApp.Application.DTOs;
using WalletApp.Application.Wallets.Commands.RegisterRet;
using WalletApp.Application.Wallets.Commands.RequestTransactionOtp;
using WalletApp.Application.Wallets.Commands.ResolveRet;
using WalletApp.Application.Wallets.Commands.SendCrypto;
using WalletApp.Application.Wallets.Queries.GetBalance;
using WalletApp.Application.Wallets.Queries.GetPrices;
using WalletApp.Application.Wallets.Queries.GetTransactions;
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

    [HttpGet("prices")]
    public async Task<IActionResult> GetPrices(CancellationToken ct)
    {
        var result = await _sender.Send(new GetPricesQuery(), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    [HttpGet("transactions")]
    public async Task<IActionResult> GetTransactions(
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var result = await _sender.Send(new GetTransactionsQuery(CurrentUserId, page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    /// <summary>
    /// Issues a one-time code (delivered via email/SMS) required to confirm a transfer.
    /// The sender requests it just before calling <c>send</c>.
    /// </summary>
    [HttpPost("send/request-otp")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> RequestSendOtp(CancellationToken ct)
    {
        var result = await _sender.Send(new RequestTransactionOtpCommand(CurrentUserId), ct);
        return result.IsSuccess ? Ok() : BadRequest(result.Error);
    }

    [HttpPost("send")]
    [EnableRateLimiting("auth")]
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

    /// <summary>
    /// Receiver publishes its current rotating Entry Token (RET). Called by the
    /// receive screen on every 30s rotation so senders can resolve the scanned QR.
    /// </summary>
    [HttpPost("ret/register")]
    public async Task<IActionResult> RegisterRet([FromBody] RegisterRetRequest request, CancellationToken ct)
    {
        var result = await _sender.Send(new RegisterRetCommand(CurrentUserId, request.Ret), ct);
        return result.IsSuccess ? Ok() : BadRequest(result.Error);
    }

    /// <summary>
    /// Sender resolves a scanned RET to the recipient's address on the chosen
    /// network. The RET is single-use and consumed by this call.
    /// </summary>
    [HttpPost("ret/resolve")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ResolveRet([FromBody] ResolveRetRequest request, CancellationToken ct)
    {
        var result = await _sender.Send(
            new ResolveRetCommand(CurrentUserId, request.Ret, request.BlockchainNetwork), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }
}
