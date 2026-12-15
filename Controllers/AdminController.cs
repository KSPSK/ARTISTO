using ARTISTO.Models;
using ARTISTO.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ARTISTO.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/admin")]
public sealed class AdminController(IModerationService moderation) : ControllerBase
{
    [HttpGet("users")]
    public Task<List<ModerationUser>> Users([FromQuery] string? search, CancellationToken token)
    {
        return moderation.GetUsersAsync(search, token);
    }

    [HttpPut("users/{id:int}/blocked")]
    public async Task<IActionResult> SetBlocked(int id, [FromBody] bool blocked, CancellationToken token)
    {
        var result = await moderation.SetBlockedAsync(id, blocked, token);
        return result.Status switch
        {
            ServiceStatus.Success => NoContent(),
            ServiceStatus.Forbidden => Forbid(),
            _ => NotFound(new ApiErrorResponse(result.ErrorMessage!))
        };
    }

    [HttpGet("listings")]
    public Task<List<ModerationListing>> Listings(CancellationToken token)
    {
        return moderation.GetListingsAsync(token);
    }

    [HttpDelete("listings/{id:int}")]
    public async Task<IActionResult> RemoveListing(int id, CancellationToken token)
    {
        return await moderation.RemoveListingAsync(id, token)
            ? NoContent()
            : NotFound(new ApiErrorResponse("Listing not found."));
    }
}
