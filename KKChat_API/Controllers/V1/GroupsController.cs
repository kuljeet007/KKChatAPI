using KKChat_API.Hubs;
using KKChat_API.Models.Common;
using KKChat_API.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace KKChat_API.Controllers.V1;

public sealed record CreateGroupRequest(string Title, string? Description, IReadOnlyList<Guid> MemberIds);
public sealed record AddMembersRequest(IReadOnlyList<Guid> MemberIds);
public sealed record UpdateRoleRequest(byte Role);
public sealed record UpdateGroupInfoRequest(string? Title, string? Description, bool? EditInfoAdminOnly, bool? SendMessageAdminOnly, bool? AddMemberAdminOnly, bool? ApproveNewMembers);
public sealed record CreatePollRequest(string Question, bool AllowMultiple, IReadOnlyList<string> Options);
public sealed record CastVoteRequest(long OptionId);
public sealed record EventRsvpRequest(byte Status);

[Authorize]
[Route("api/v1")]
public sealed class GroupsController(
    IGroupFeaturesRepository groupRepo,
    IHubContext<ChatHub> chatHub) : ApiControllerBase
{
    [HttpPost("conversations/group")]
    public async Task<IActionResult> CreateGroup([FromBody] CreateGroupRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Title))
            return ToProblem(ApiError.BadRequest("TITLE_REQUIRED", "Group title is required."));

        var conv = await groupRepo.CreateGroupAsync(CurrentUserId, req.Title.Trim(), req.Description?.Trim(), req.MemberIds, ct);
        return conv is not null ? Created($"/api/v1/conversations/{conv.Id}", conv) : ToProblem(ApiError.Internal("GROUP_CREATE_FAILED", "Could not create group."));
    }

    [HttpGet("conversations/{conversationId:guid}/members")]
    public async Task<IActionResult> GetMembers(Guid conversationId, CancellationToken ct) =>
        Ok(await groupRepo.GetMembersAsync(CurrentUserId, conversationId, ct));

    [HttpPost("conversations/{conversationId:guid}/members")]
    public async Task<IActionResult> AddMembers(Guid conversationId, [FromBody] AddMembersRequest req, CancellationToken ct) =>
        await groupRepo.AddMembersBatchAsync(CurrentUserId, conversationId, req.MemberIds, ct)
            ? Ok(new { added = true })
            : ToProblem(ApiError.Forbidden("ADMIN_REQUIRED", "Only admins can add members."));

    [HttpPatch("conversations/{conversationId:guid}/members/{targetUserId:guid}/role")]
    public async Task<IActionResult> UpdateRole(Guid conversationId, Guid targetUserId, [FromBody] UpdateRoleRequest req, CancellationToken ct) =>
        await groupRepo.UpdateMemberRoleAsync(CurrentUserId, conversationId, targetUserId, req.Role, ct)
            ? Ok(new { updated = true })
            : ToProblem(ApiError.Forbidden("ADMIN_REQUIRED", "Not permitted to change member role."));

    [HttpDelete("conversations/{conversationId:guid}/members/{targetUserId:guid}")]
    public async Task<IActionResult> RemoveMember(Guid conversationId, Guid targetUserId, CancellationToken ct) =>
        await groupRepo.RemoveOrLeaveAsync(CurrentUserId, conversationId, targetUserId, ct)
            ? NoContent()
            : ToProblem(ApiError.Forbidden("ADMIN_REQUIRED", "Not permitted to remove member."));

    [HttpPost("conversations/{conversationId:guid}/leave")]
    public async Task<IActionResult> Leave(Guid conversationId, CancellationToken ct) =>
        await groupRepo.RemoveOrLeaveAsync(CurrentUserId, conversationId, CurrentUserId, ct)
            ? NoContent()
            : ToProblem(ApiError.NotFound("NOT_MEMBER", "You are not a member of this group."));

    [HttpPatch("conversations/{conversationId:guid}")]
    public async Task<IActionResult> UpdateInfo(Guid conversationId, [FromBody] UpdateGroupInfoRequest req, CancellationToken ct) =>
        await groupRepo.UpdateInfoAsync(CurrentUserId, conversationId, req.Title, req.Description, req.EditInfoAdminOnly, req.SendMessageAdminOnly, req.AddMemberAdminOnly, req.ApproveNewMembers, ct)
            ? Ok(new { updated = true })
            : ToProblem(ApiError.Forbidden("ADMIN_REQUIRED", "Not permitted to update group info."));

    [HttpPost("conversations/{conversationId:guid}/invite-link")]
    public async Task<IActionResult> ResetInviteLink(Guid conversationId, CancellationToken ct)
    {
        var code = await groupRepo.ResetInviteLinkAsync(CurrentUserId, conversationId, ct);
        return code is not null ? Ok(new { inviteCode = code, inviteUrl = $"https://kkchat.app/invite/{code}" }) : ToProblem(ApiError.Forbidden("ADMIN_REQUIRED", "Only admins can reset invite link."));
    }

    [HttpPost("invite/{code}/join")]
    public async Task<IActionResult> JoinByInvite(string code, CancellationToken ct) =>
        Ok(await groupRepo.JoinByInviteAsync(CurrentUserId, code, ct));

    [HttpPost("conversations/{conversationId:guid}/polls")]
    public async Task<IActionResult> CreatePoll(Guid conversationId, [FromBody] CreatePollRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Question) || req.Options.Count < 2 || req.Options.Count > 12)
            return ToProblem(ApiError.BadRequest("INVALID_POLL", "Poll needs a question and 2–12 options."));

        var rows = await groupRepo.CreatePollAsync(conversationId, CurrentUserId, req.Question.Trim(), req.AllowMultiple, req.Options, ct);
        return Ok(rows);
    }

    [HttpPost("polls/{pollMessageId:long}/vote")]
    public async Task<IActionResult> Vote(long pollMessageId, [FromBody] CastVoteRequest req, CancellationToken ct)
    {
        var rows = await groupRepo.CastVoteAsync(CurrentUserId, pollMessageId, req.OptionId, ct);
        await chatHub.Clients.All.SendAsync("PollUpdated", new { pollMessageId, options = rows }, ct);
        return Ok(rows);
    }

    [HttpPost("events/{eventMessageId:long}/rsvp")]
    public async Task<IActionResult> Rsvp(long eventMessageId, [FromBody] EventRsvpRequest req, CancellationToken ct)
    {
        if (req.Status is < 1 or > 3)
            return ToProblem(ApiError.BadRequest("INVALID_RSVP", "Status must be 1 (Going), 2 (Maybe), or 3 (Declined)."));

        await groupRepo.UpsertEventRsvpAsync(CurrentUserId, eventMessageId, req.Status, ct);
        return Ok(new { saved = true });
    }
}
