using KKChat_API.Hubs;
using KKChat_API.Models.Common;
using KKChat_API.Repositories;
using KKChat_API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace KKChat_API.Controllers.V1;

public sealed record SealedEnvelopeRequest(Guid RecipientUserId, string SealedPayloadBase64);

[Route("api/v1/e2ee")]
public sealed class E2EEController(
    IE2EERepository e2eeRepo,
    ISealedSenderService sealedSender,
    IHubContext<ChatHub> chatHub) : ApiControllerBase
{
    [Authorize]
    [HttpPut("keys")]
    public async Task<IActionResult> UploadKeyBundle([FromBody] UploadKeyBundleRequest request, CancellationToken ct)
    {
        if (CurrentDeviceId == Guid.Empty)
            return ToProblem(ApiError.BadRequest("MISSING_DEVICE", "Authenticated device ID required."));

        var counts = await e2eeRepo.UploadKeyBundleAsync(CurrentUserId, CurrentDeviceId, request, ct);
        return Ok(counts);
    }

    [Authorize]
    [HttpGet("keys/counts")]
    public async Task<IActionResult> GetCounts(CancellationToken ct) =>
        Ok(await e2eeRepo.GetCountsAsync(CurrentDeviceId, ct));

    [Authorize]
    [HttpPost("keys/claim/{targetUserId:guid}")]
    public async Task<IActionResult> ClaimBundle(Guid targetUserId, CancellationToken ct)
    {
        var bundles = await e2eeRepo.ClaimBundleAsync(targetUserId, ct);
        var dto = bundles.Select(b => new
        {
            b.DeviceId,
            b.RegistrationId,
            identityKeyPublic = Convert.ToBase64String(b.IdentityKeyPublic),
            b.SignedPreKeyId,
            signedPreKeyPublic = Convert.ToBase64String(b.SignedPreKeyPublic),
            signedPreKeySignature = Convert.ToBase64String(b.SignedPreKeySignature),
            b.KyberLastResortPreKeyId,
            kyberLastResortPreKeyPub = Convert.ToBase64String(b.KyberLastResortPreKeyPub),
            kyberLastResortSignature = Convert.ToBase64String(b.KyberLastResortSignature),
            oneTimePreKeyId = b.OneTimePreKeyId,
            oneTimePreKeyPublic = b.OneTimePreKeyPublic is not null ? Convert.ToBase64String(b.OneTimePreKeyPublic) : null,
            kyberOneTimePreKeyId = b.KyberOneTimePreKeyId,
            kyberOneTimePreKeyPublic = b.KyberOneTimePreKeyPublic is not null ? Convert.ToBase64String(b.KyberOneTimePreKeyPublic) : null
        });
        return Ok(dto);
    }

    [Authorize]
    [HttpGet("sealed-sender/certificate")]
    public IActionResult GetSealedSenderCertificate() =>
        Ok(sealedSender.IssueCertificate(CurrentUserId, CurrentDeviceId));

    /// <summary>
    /// Unauthenticated anonymous relay endpoint: accepts ONLY opaque Sealed Sender ciphertext envelopes
    /// so the server never learns or logs who sent the message!
    /// </summary>
    [AllowAnonymous]
    [HttpPost("sealed-sender/send")]
    public async Task<IActionResult> RelaySealedEnvelope([FromBody] SealedEnvelopeRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.SealedPayloadBase64))
            return ToProblem(ApiError.BadRequest("EMPTY_ENVELOPE", "Sealed envelope payload is required."));

        await chatHub.Clients.Group($"user:{req.RecipientUserId}").SendAsync("ReceiveSealedEnvelope", new
        {
            sealedPayloadBase64 = req.SealedPayloadBase64
        }, ct);

        return Accepted(new { relayed = true });
    }
}
