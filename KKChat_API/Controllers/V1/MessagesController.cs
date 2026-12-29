using KKChat_API.Models.Common;
using KKChat_API.Models.DTOs;
using KKChat_API.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KKChat_API.Controllers.V1;

[Authorize]
[Route("api/v1/messages")]
public sealed class MessagesController(IChatRepository chatRepo) : ApiControllerBase
{
    [HttpPost("{messageId:long}/star")]
    public async Task<IActionResult> ToggleStar(long messageId, CancellationToken ct) =>
        Ok(new { isStarred = await chatRepo.ToggleStarAsync(CurrentUserId, messageId, ct) });

    [HttpPost("{messageId:long}/pin")]
    public async Task<IActionResult> TogglePin(long messageId, [FromQuery] int hours = 168, CancellationToken ct = default)
    {
        var res = await chatRepo.TogglePinAsync(CurrentUserId, messageId, Math.Clamp(hours, 1, 720), ct);
        return res is not null ? Ok(res) : ToProblem(ApiError.Forbidden("PIN_FORBIDDEN", "Cannot pin this message."));
    }

    [HttpGet("starred")]
    public async Task<IActionResult> GetStarred(CancellationToken ct) =>
        Ok(await chatRepo.GetStarredAsync(CurrentUserId, ct));

    [HttpGet("search")]
    public async Task<IActionResult> Search(
        [FromQuery] string q,
        [FromQuery] Guid? convId = null,
        [FromQuery] int limit = 40,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(q))
            return Ok(Array.Empty<SearchMessageDto>());
        return Ok(await chatRepo.SearchMessagesAsync(CurrentUserId, q.Trim(), convId, limit, ct));
    }
}
