using KKChat_API.Models.Common;
using KKChat_API.Models.DTOs;
using KKChat_API.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KKChat_API.Controllers.V1;

[Authorize]
[Route("api/v1/privacy")]
public sealed class PrivacyController(IUserRepository userRepo) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var settings = await userRepo.GetPrivacyAsync(CurrentUserId, ct);
        return settings is not null ? Ok(settings) : ToProblem(ApiError.NotFound("PRIVACY_NOT_FOUND", "Privacy settings not found."));
    }

    [HttpPatch]
    public async Task<IActionResult> Update([FromBody] UpdatePrivacyRequest request, CancellationToken ct)
    {
        var updated = await userRepo.UpsertPrivacyAsync(CurrentUserId, request, ct);
        return updated is not null ? Ok(updated) : ToProblem(ApiError.Internal("UPDATE_FAILED", "Could not update privacy settings."));
    }
}
