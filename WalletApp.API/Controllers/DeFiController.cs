using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WalletApp.Application.DeFi.Queries.GetYields;

namespace WalletApp.API.Controllers;

[ApiController]
[Route("api/v1/defi")]
[Authorize]
public sealed class DeFiController : ControllerBase
{
    private readonly ISender _sender;

    public DeFiController(ISender sender) => _sender = sender;

    [HttpGet("yields")]
    public async Task<IActionResult> GetYields(CancellationToken ct)
    {
        var result = await _sender.Send(new GetYieldsQuery(), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }
}
