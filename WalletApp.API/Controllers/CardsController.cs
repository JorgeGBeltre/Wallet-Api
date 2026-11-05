using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using WalletApp.Application.Cards.Commands.AddCard;
using WalletApp.Application.Cards.Commands.DeleteCard;
using WalletApp.Application.Cards.Commands.SetDefaultCard;
using WalletApp.Application.Cards.Queries.GetCards;
using WalletApp.Application.DTOs;

namespace WalletApp.API.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public sealed class CardsController : ControllerBase
{
    private readonly ISender _sender;

    public CardsController(ISender sender) => _sender = sender;

    private Guid CurrentUserId => Guid.Parse(User.FindFirstValue("sub")!);

    [HttpGet]
    public async Task<IActionResult> GetCards(CancellationToken ct)
    {
        var result = await _sender.Send(new GetCardsByUserQuery(CurrentUserId), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    [HttpPost]
    public async Task<IActionResult> AddCard([FromBody] AddCardRequest request, CancellationToken ct)
    {
        var result = await _sender.Send(new AddCardCommand(CurrentUserId, request), ct);
        return result.IsSuccess ? CreatedAtAction(nameof(GetCards), result.Value) : BadRequest(result.Error);
    }

    [HttpPatch("{cardId:guid}/default")]
    public async Task<IActionResult> SetDefaultCard(Guid cardId, CancellationToken ct)
    {
        var result = await _sender.Send(new SetDefaultCardCommand(CurrentUserId, cardId), ct);
        return result.IsSuccess ? Ok() : NotFound(result.Error);
    }

    [HttpDelete("{cardId:guid}")]
    public async Task<IActionResult> DeleteCard(Guid cardId, CancellationToken ct)
    {
        var result = await _sender.Send(new DeleteCardCommand(CurrentUserId, cardId), ct);
        return result.IsSuccess ? NoContent() : NotFound(result.Error);
    }
}
