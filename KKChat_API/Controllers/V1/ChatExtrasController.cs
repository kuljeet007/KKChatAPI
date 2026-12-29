using KKChat_API.Models.Common;
using KKChat_API.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KKChat_API.Controllers.V1;

public sealed record EnqueueScheduledRequest(Guid ConversationId, string Body, bool IsSilent, DateTime ScheduledForUtc);
public sealed record UpsertFolderRequest(Guid? FolderId, string Name, string? Icon, string? ColorHex, IReadOnlyList<Guid> ConversationIds);

[Authorize]
[Route("api/v1")]
public sealed class ChatExtrasController(IGroupFeaturesRepository repo) : ApiControllerBase
{
    [HttpPost("scheduled-messages")]
    public async Task<IActionResult> Schedule([FromBody] EnqueueScheduledRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Body) || req.ScheduledForUtc <= DateTime.UtcNow)
            return ToProblem(ApiError.BadRequest("INVALID_SCHEDULE", "Message body is required and scheduled time must be in the future (UTC)."));

        return Ok(await repo.EnqueueScheduledAsync(req.ConversationId, CurrentUserId, req.Body.Trim(), req.IsSilent, req.ScheduledForUtc, ct));
    }

    [HttpGet("scheduled-messages")]
    public async Task<IActionResult> GetScheduled(CancellationToken ct) =>
        Ok(await repo.GetMyScheduledAsync(CurrentUserId, ct));

    [HttpDelete("scheduled-messages/{id:long}")]
    public async Task<IActionResult> CancelScheduled(long id, CancellationToken ct) =>
        await repo.CancelScheduledAsync(CurrentUserId, id, ct) > 0
            ? NoContent()
            : ToProblem(ApiError.NotFound("NOT_FOUND", "Scheduled message not found."));

    [HttpGet("folders")]
    public async Task<IActionResult> GetFolders(CancellationToken ct)
    {
        var rows = await repo.GetFoldersAsync(CurrentUserId, ct);
        var folders = rows
            .GroupBy(r => new { r.Id, r.Name, r.Icon, r.ColorHex, r.SortOrder })
            .Select(g => new
            {
                g.Key.Id,
                g.Key.Name,
                g.Key.Icon,
                g.Key.ColorHex,
                g.Key.SortOrder,
                conversationIds = g.Where(x => x.ConversationId.HasValue).Select(x => x.ConversationId!.Value).ToArray()
            });
        return Ok(folders);
    }

    [HttpPut("folders")]
    public async Task<IActionResult> UpsertFolder([FromBody] UpsertFolderRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name))
            return ToProblem(ApiError.BadRequest("NAME_REQUIRED", "Folder name is required."));

        await repo.UpsertFolderAsync(CurrentUserId, req.FolderId, req.Name.Trim(), req.Icon, req.ColorHex, req.ConversationIds, ct);
        return Ok(new { saved = true });
    }
}
