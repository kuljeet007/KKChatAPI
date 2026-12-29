using FluentValidation;
using KKChat_API.Models.Common;
using KKChat_API.Models.DTOs;
using KKChat_API.Repositories;
using KKChat_API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace KKChat_API.Controllers.V1;

[Authorize]
[Route("api/v1/users")]
public sealed class UsersController(IUserRepository userRepo, IStorageService storage) : ApiControllerBase
{
    private static readonly HashSet<string> AllowedImageExts = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp" };

    [HttpGet("me")]
    public async Task<IActionResult> GetMe(CancellationToken ct)
    {
        var profile = await userRepo.GetByIdAsync(CurrentUserId, CurrentUserId, ct);
        return profile is not null ? Ok(profile) : ToProblem(ApiError.NotFound("USER_NOT_FOUND", "User not found."));
    }

    [HttpPatch("me")]
    public async Task<IActionResult> UpdateMe(
        [FromBody] UpdateProfileRequest request,
        [FromServices] IValidator<UpdateProfileRequest> validator,
        CancellationToken ct)
    {
        var check = await validator.ValidateAsync(request, ct);
        if (!check.IsValid)
            return ToProblem(ApiError.BadRequest("VALIDATION_ERROR", check.Errors[0].ErrorMessage));

        try
        {
            var updated = await userRepo.UpdateProfileAsync(CurrentUserId, request.DisplayName.Trim(), request.Username.Trim().ToLowerInvariant(), request.About?.Trim(), ct);
            return updated is not null ? Ok(updated) : ToProblem(ApiError.NotFound("USER_NOT_FOUND", "User not found."));
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            return ToProblem(ApiError.Conflict("USERNAME_TAKEN", "That username is already taken."));
        }
    }

    [HttpPost("me/avatar")]
    [RequestSizeLimit(8 * 1024 * 1024)]
    public async Task<IActionResult> UploadAvatar(IFormFile file, CancellationToken ct)
    {
        if (file.Length == 0)
            return ToProblem(ApiError.BadRequest("EMPTY_FILE", "Avatar file is empty."));

        var ext = Path.GetExtension(file.FileName);
        if (!AllowedImageExts.Contains(ext))
            return ToProblem(ApiError.BadRequest("INVALID_TYPE", "Only jpg, png, or webp images are allowed."));

        await using var stream = file.OpenReadStream();
        var key = await storage.SaveAsync("avatars", ext, stream, ct);
        var url = storage.GetPublicUrl(key);

        await userRepo.UpdateAvatarAsync(CurrentUserId, url, url, null, ct);
        return Ok(new { avatarUrl = url, avatarThumbUrl = url });
    }

    [HttpDelete("me/avatar")]
    public async Task<IActionResult> DeleteAvatar(CancellationToken ct)
    {
        await userRepo.UpdateAvatarAsync(CurrentUserId, null, null, null, ct);
        return NoContent();
    }

    [HttpGet("check-username")]
    [AllowAnonymous]
    public async Task<IActionResult> CheckUsername([FromQuery] string username, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(username) || username.Length < 3)
            return Ok(new UsernameCheckResponse(username, false));

        Guid? exclude = User.Identity?.IsAuthenticated == true ? CurrentUserId : null;
        var available = await userRepo.IsUsernameAvailableAsync(username.Trim(), exclude, ct);
        return Ok(new UsernameCheckResponse(username.Trim().ToLowerInvariant(), available));
    }

    [HttpGet("search")]
    public async Task<IActionResult> Search([FromQuery] string q, [FromQuery] int limit = 25, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(q) || q.Trim().Length < 2)
            return Ok(Array.Empty<UserSummaryDto>());

        return Ok(await userRepo.SearchAsync(CurrentUserId, q.Trim(), Math.Clamp(limit, 1, 50), ct));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        var user = await userRepo.GetByIdAsync(CurrentUserId, id, ct);
        return user is not null ? Ok(user) : ToProblem(ApiError.NotFound("USER_NOT_FOUND", "User not found."));
    }
}
