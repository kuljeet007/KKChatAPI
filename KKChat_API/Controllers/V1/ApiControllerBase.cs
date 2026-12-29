using System.Security.Claims;
using KKChat_API.Models.Common;
using Microsoft.AspNetCore.Mvc;

namespace KKChat_API.Controllers.V1;

[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    protected Guid CurrentUserId
    {
        get
        {
            var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
            return Guid.TryParse(raw, out var id) ? id : throw new UnauthorizedAccessException("Invalid user claim.");
        }
    }

    protected Guid CurrentDeviceId
    {
        get
        {
            var raw = User.FindFirstValue("device_id");
            return Guid.TryParse(raw, out var id) ? id : Guid.Empty;
        }
    }

    protected IActionResult ToProblem(ApiError error) => Problem(
        statusCode: (int)error.Kind,
        title: error.Code,
        detail: error.Message,
        instance: HttpContext.Request.Path);

    protected IActionResult ToActionResult<T>(Result<T> result) =>
        result.Match(value => Ok(value), ToProblem);
}
