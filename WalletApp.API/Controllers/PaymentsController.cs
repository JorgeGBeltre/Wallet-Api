using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WalletApp.Application.DTOs;
using WalletApp.Application.Payments.Commands.CancelPayment;
using WalletApp.Application.Payments.Commands.ProcessPayment;
using WalletApp.Application.Payments.Queries.GetPaymentById;

namespace WalletApp.API.Controllers;

[ApiController]
[Route("api/v1/payments")]
[Authorize]
public class PaymentsController : ControllerBase
{
    private readonly ISender _sender;

    public PaymentsController(ISender sender)
    {
        _sender = sender;
    }

    private Guid CurrentUserId => Guid.Parse(User.FindFirstValue("sub")!);

    /// <summary>
    /// Initiates or charges a payment using a pre-authorized Payment Token.
    /// Supports idempotency via the "Idempotency-Key" HTTP header.
    /// </summary>
    [HttpPost]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(PaymentResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ProcessPayment([FromBody] CreatePaymentRequest request, CancellationToken cancellationToken)
    {
        var idempotencyKey = Request.Headers["Idempotency-Key"].ToString();
        var command = new ProcessPaymentCommand(CurrentUserId, request, string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey);
        var result = await _sender.Send(command, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    /// <summary>
    /// Gets the current state and audit record of a payment transaction.
    /// </summary>
    [HttpGet("{paymentId:guid}")]
    [ProducesResponseType(typeof(PaymentResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPayment(Guid paymentId, CancellationToken cancellationToken)
    {
        var isAdmin = User.IsInRole("Administrator") || User.IsInRole("Admin");
        var result = await _sender.Send(new GetPaymentByIdQuery(CurrentUserId, paymentId, isAdmin), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : NotFound(result.Error);
    }

    /// <summary>
    /// Cancels a pending or uncaptured payment transaction.
    /// </summary>
    [HttpPost("{paymentId:guid}/cancel")]
    [ProducesResponseType(typeof(PaymentResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CancelPayment(Guid paymentId, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new CancelPaymentCommand(CurrentUserId, paymentId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }
}
