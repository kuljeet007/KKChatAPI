using FluentValidation;
using KKChat_API.Models.Common;
using KKChat_API.Models.DTOs;
using KKChat_API.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KKChat_API.Controllers.V1;

[Authorize]
[Route("api/v1/contacts")]
public sealed class ContactsController(IUserRepository userRepo) : ApiControllerBase
{
    [HttpPost("sync")]
    public async Task<IActionResult> Sync(
        [FromBody] SyncContactsRequest request,
        [FromServices] IValidator<SyncContactsRequest> validator,
        CancellationToken ct)
    {
        var check = await validator.ValidateAsync(request, ct);
        if (!check.IsValid)
            return ToProblem(ApiError.BadRequest("VALIDATION_ERROR", check.Errors[0].ErrorMessage));

        return Ok(await userRepo.SyncContactsAsync(CurrentUserId, request.Contacts, ct));
    }

    [HttpGet]
    public async Task<IActionResult> GetList(CancellationToken ct) =>
        Ok(await userRepo.GetContactsAsync(CurrentUserId, ct));
}
