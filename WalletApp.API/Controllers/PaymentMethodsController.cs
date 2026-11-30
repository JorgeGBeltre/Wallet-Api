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
using WalletApp.Application.PaymentMethods.Commands.DeletePaymentMethod;
using WalletApp.Application.PaymentMethods.Queries.GetCustomerPaymentMethods;
using WalletApp.Application.Payments.Commands.TokenizeNfcCard;

namespace WalletApp.API.Controllers;

[ApiController]
[Route("api/v1/payment-methods")]
[Authorize]
public class PaymentMethodsController : ControllerBase
{
    private readonly ISender _sender;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public PaymentMethodsController(ISender sender, IHttpContextAccessor httpContextAccessor)
    {
        _sender = sender;
        _httpContextAccessor = httpContextAccessor;
    }

    private Guid CurrentUserId => Guid.Parse(User.FindFirstValue("sub")!);

    /// <summary>
    /// Tokenizes contactless card data read via NFC and binds the resulting token to the user.
    /// PCI-DSS: Raw PAN and sensitive data are never persisted; only the token is retained.
    /// </summary>
    [HttpPost("nfc/tokenize")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(TokenizeNfcCardResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> TokenizeNfcCard([FromBody] TokenizeNfcCardRequest request, CancellationToken cancellationToken)
    {
        var clientIp = _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
        var command = new TokenizeNfcCardCommand(CurrentUserId, request, clientIp);
        var result = await _sender.Send(command, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    /// <summary>
    /// Retrieves all saved tokenized payment methods for a customer.
    /// </summary>
    [HttpGet("customers/{customerId:guid}")]
    [ProducesResponseType(typeof(System.Collections.Generic.IReadOnlyList<PaymentMethodDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCustomerPaymentMethods(Guid customerId, CancellationToken cancellationToken)
    {
        // Enforce user can only access their own payment methods unless admin
        if (customerId != CurrentUserId && !User.IsInRole("Administrator") && !User.IsInRole("Admin"))
        {
            return Forbid();
        }

        var result = await _sender.Send(new GetCustomerPaymentMethodsQuery(customerId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    /// <summary>
    /// Removes/deactivates a saved payment method.
    /// </summary>
    [HttpDelete("{paymentMethodId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeletePaymentMethod(Guid paymentMethodId, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new DeletePaymentMethodCommand(CurrentUserId, paymentMethodId), cancellationToken);
        return result.IsSuccess ? NoContent() : NotFound(result.Error);
    }
}
