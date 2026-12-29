using Microsoft.AspNetCore.Mvc;

namespace KKChat_API.Controllers.V1;

[ApiController]
[Route("api/v1/system")]
public sealed class SystemController(TimeProvider timeProvider) : ControllerBase
{
    [HttpGet("info")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult GetInfo() => Ok(new
    {
        app = "KKChat API",
        version = "1.0.0",
        framework = ".NET 11",
        pushEngine = "KKPush (MQTT5, Zero FCM)",
        utcTime = timeProvider.GetUtcNow()
    });
}
