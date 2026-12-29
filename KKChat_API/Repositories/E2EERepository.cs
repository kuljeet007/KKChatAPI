using System.Data;
using Dapper;

namespace KKChat_API.Repositories;

public sealed record PreKeyItemDto(byte KeyType, int KeyId, string PublicKeyBase64);

public sealed record UploadKeyBundleRequest(
    int RegistrationId,
    string IdentityKeyPublicBase64,
    int SignedPreKeyId,
    string SignedPreKeyPublicBase64,
    string SignedPreKeySignatureBase64,
    int KyberLastResortPreKeyId,
    string KyberLastResortPreKeyPubBase64,
    string KyberLastResortSignatureBase64,
    IReadOnlyList<PreKeyItemDto> OneTimePreKeys);

public sealed record PreKeyCountsDto(int X25519Available, int KyberAvailable);

public sealed record ClaimedPreKeyBundleRow(
    Guid DeviceId,
    int RegistrationId,
    byte[] IdentityKeyPublic,
    int SignedPreKeyId,
    byte[] SignedPreKeyPublic,
    byte[] SignedPreKeySignature,
    int KyberLastResortPreKeyId,
    byte[] KyberLastResortPreKeyPub,
    byte[] KyberLastResortSignature,
    int? OneTimePreKeyId,
    byte[]? OneTimePreKeyPublic,
    int? KyberOneTimePreKeyId,
    byte[]? KyberOneTimePreKeyPublic);

public interface IE2EERepository
{
    Task<PreKeyCountsDto> UploadKeyBundleAsync(Guid userId, Guid deviceId, UploadKeyBundleRequest req, CancellationToken ct);
    Task<PreKeyCountsDto> GetCountsAsync(Guid deviceId, CancellationToken ct);
    Task<IReadOnlyList<ClaimedPreKeyBundleRow>> ClaimBundleAsync(Guid targetUserId, CancellationToken ct);
}

public sealed class E2EERepository(ISqlExecutor sql) : IE2EERepository
{
    public async Task<PreKeyCountsDto> UploadKeyBundleAsync(Guid userId, Guid deviceId, UploadKeyBundleRequest req, CancellationToken ct)
    {
        var table = new DataTable();
        table.Columns.Add("KeyType", typeof(byte));
        table.Columns.Add("KeyId", typeof(int));
        table.Columns.Add("PublicKey", typeof(byte[]));

        foreach (var opk in req.OneTimePreKeys)
            table.Rows.Add(opk.KeyType, opk.KeyId, Convert.FromBase64String(opk.PublicKeyBase64));

        var p = new DynamicParameters();
        p.Add("@UserId", userId);
        p.Add("@DeviceId", deviceId);
        p.Add("@RegistrationId", req.RegistrationId);
        p.Add("@IdentityKeyPublic", Convert.FromBase64String(req.IdentityKeyPublicBase64));
        p.Add("@SignedPreKeyId", req.SignedPreKeyId);
        p.Add("@SignedPreKeyPublic", Convert.FromBase64String(req.SignedPreKeyPublicBase64));
        p.Add("@SignedPreKeySignature", Convert.FromBase64String(req.SignedPreKeySignatureBase64));
        p.Add("@KyberLastResortPreKeyId", req.KyberLastResortPreKeyId);
        p.Add("@KyberLastResortPreKeyPub", Convert.FromBase64String(req.KyberLastResortPreKeyPubBase64));
        p.Add("@KyberLastResortSignature", Convert.FromBase64String(req.KyberLastResortSignatureBase64));
        p.Add("@OneTimePreKeys", table.AsTableValuedParameter("dbo.udtt_PreKeyBatch"));

        return (await sql.QuerySingleOrDefaultAsync<PreKeyCountsDto>("dbo.usp_E2EE_UploadKeyBundle", p, ct))
            ?? new PreKeyCountsDto(0, 0);
    }

    public async Task<PreKeyCountsDto> GetCountsAsync(Guid deviceId, CancellationToken ct) =>
        (await sql.QuerySingleOrDefaultAsync<PreKeyCountsDto>("dbo.usp_E2EE_GetPreKeyCounts", new { DeviceId = deviceId }, ct))
        ?? new PreKeyCountsDto(0, 0);

    public Task<IReadOnlyList<ClaimedPreKeyBundleRow>> ClaimBundleAsync(Guid targetUserId, CancellationToken ct) =>
        sql.QueryAsync<ClaimedPreKeyBundleRow>("dbo.usp_E2EE_ClaimPreKeyBundle", new { TargetUserId = targetUserId }, ct);
}
