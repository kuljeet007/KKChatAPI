using KKChat_API.Models.Common;
using KKChat_API.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KKChat_API.Controllers.V1;

[Authorize]
[Route("api/v1/devices")]
public sealed class DevicesController(IPushRepository pushRepo) : ApiControllerBase
{
    [HttpPut("push-endpoint")]
    public async Task<IActionResult> RegisterPushEndpoint([FromBody] UpsertPushEndpointRequest req, CancellationToken ct)
    {
        if (CurrentDeviceId == Guid.Empty)
            return ToProblem(ApiError.BadRequest("MISSING_DEVICE", "Authenticated device ID is required."));
        if (req.Engine is < 1 or > 4 || string.IsNullOrWhiteSpace(req.TopicOrToken))
            return ToProblem(ApiError.BadRequest("INVALID_ENDPOINT", "Valid push engine (1–4) and topic/token are required."));

        await pushRepo.UpsertEndpointAsync(CurrentDeviceId, CurrentUserId, req, ct);
        return Ok(new { registered = true, engine = req.Engine });
    }

    [HttpDelete("push-endpoint")]
    public async Task<IActionResult> UnregisterPushEndpoint(CancellationToken ct)
    {
        await pushRepo.DeleteEndpointAsync(CurrentDeviceId, CurrentUserId, ct);
        return NoContent();
    }
}
