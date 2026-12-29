using KKChat_API.Models.Common;
using KKChat_API.Models.DTOs;
using KKChat_API.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KKChat_API.Controllers.V1;

[Authorize]
[Route("api/v1/conversations")]
public sealed class ConversationsController(IChatRepository chatRepo) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetList([FromQuery] string filter = "all", CancellationToken ct = default)
    {
        var allowed = filter is "all" or "unread" or "favorites" or "groups" or "archived" ? filter : "all";
        return Ok(await chatRepo.GetConversationsAsync(CurrentUserId, allowed, ct));
    }

    [HttpPost("direct")]
    public async Task<IActionResult> GetOrCreateDirect([FromBody] CreateDirectConversationRequest request, CancellationToken ct)
    {
        var conv = await chatRepo.GetOrCreateDirectAsync(CurrentUserId, request.PeerUserId, ct);
        return conv is not null ? Ok(conv) : ToProblem(ApiError.BadRequest("INVALID_PEER", "Could not create conversation."));
    }

    [HttpGet("self")]
    public async Task<IActionResult> GetOrCreateSelf(CancellationToken ct) =>
        Ok(await chatRepo.GetOrCreateSelfAsync(CurrentUserId, ct));

    [HttpGet("{conversationId:guid}")]
    public async Task<IActionResult> GetById(Guid conversationId, CancellationToken ct)
    {
        var conv = await chatRepo.GetConversationByIdAsync(CurrentUserId, conversationId, ct);
        return conv is not null ? Ok(conv) : ToProblem(ApiError.NotFound("CONV_NOT_FOUND", "Conversation not found."));
    }

    [HttpPatch("{conversationId:guid}/settings")]
    public async Task<IActionResult> UpdateSettings(
        Guid conversationId,
        [FromBody] UpdateConversationSettingsRequest request,
        CancellationToken ct)
    {
        var updated = await chatRepo.UpdateSettingsAsync(CurrentUserId, conversationId, request, ct);
        return updated is not null ? Ok(updated) : ToProblem(ApiError.NotFound("CONV_NOT_FOUND", "Conversation not found."));
    }

    [HttpDelete("{conversationId:guid}/clear")]
    public async Task<IActionResult> Clear(Guid conversationId, CancellationToken ct)
    {
        await chatRepo.ClearForUserAsync(CurrentUserId, conversationId, ct);
        return NoContent();
    }

    [HttpGet("{conversationId:guid}/messages")]
    public async Task<IActionResult> GetMessages(
        Guid conversationId,
        [FromQuery] long? beforeId = null,
        [FromQuery] int limit = 40,
        CancellationToken ct = default) =>
        Ok(await chatRepo.GetMessagesPageAsync(CurrentUserId, conversationId, beforeId, limit, ct));
}
