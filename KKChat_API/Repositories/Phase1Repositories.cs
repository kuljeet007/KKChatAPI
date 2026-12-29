using System.Data;
using Dapper;
using KKChat_API.Models.DTOs;

namespace KKChat_API.Repositories;

// Internal SP projection records
public sealed record OtpVerifyRow(bool IsValid, string Reason);
public sealed record LoginUserRow(
    Guid Id,
    string? PhoneNumber,
    string? CountryCode,
    string? Email,
    string Username,
    string? PasswordHash,
    string DisplayName,
    string? About,
    string? AvatarUrl,
    string? AvatarThumbUrl,
    string? AvatarBlurHash,
    bool IsVerified,
    bool IsActive,
    bool IsDeleted);
public sealed record RotateTokenRow(bool IsValid, string Reason, Guid? UserId, Guid? DeviceId, string? Username);

public interface IAuthRepository
{
    Task<long> CreateOtpAsync(string target, string codeHash, byte purpose, DateTime expiresAt, CancellationToken ct);
    Task<OtpVerifyRow> VerifyAndConsumeOtpAsync(string target, string codeHash, byte purpose, CancellationToken ct);
    Task<UserProfileDto> RegisterUserAsync(string? phone, string? countryCode, string? email, string username, string? passwordHash, string displayName, bool isVerified, CancellationToken ct);
    Task<LoginUserRow?> GetUserForLoginAsync(string identifier, CancellationToken ct);
    Task<Guid> CreateDeviceSessionAsync(Guid userId, Guid? existingDeviceId, string deviceName, byte platform, string appVersion, string refreshTokenHash, DateTime expiresAt, CancellationToken ct);
    Task<RotateTokenRow> RotateRefreshTokenAsync(string oldHash, string newHash, DateTime newExpiresAt, CancellationToken ct);
    Task<IReadOnlyList<DeviceDto>> GetDevicesAsync(Guid userId, CancellationToken ct);
    Task<int> RevokeDeviceAsync(Guid userId, Guid deviceId, CancellationToken ct);
}

public sealed class AuthRepository(ISqlExecutor sql) : IAuthRepository
{
    public Task<long> CreateOtpAsync(string target, string codeHash, byte purpose, DateTime expiresAt, CancellationToken ct) =>
        sql.ExecuteScalarAsync<long>("dbo.usp_Auth_CreateOtp", new { Target = target, CodeHash = codeHash, Purpose = purpose, ExpiresAt = expiresAt }, ct);

    public async Task<OtpVerifyRow> VerifyAndConsumeOtpAsync(string target, string codeHash, byte purpose, CancellationToken ct) =>
        (await sql.QuerySingleOrDefaultAsync<OtpVerifyRow>("dbo.usp_Auth_VerifyAndConsumeOtp", new { Target = target, CodeHash = codeHash, Purpose = purpose }, ct))
        ?? new OtpVerifyRow(false, "OTP_NOT_FOUND");

    public async Task<UserProfileDto> RegisterUserAsync(string? phone, string? countryCode, string? email, string username, string? passwordHash, string displayName, bool isVerified, CancellationToken ct) =>
        (await sql.QuerySingleOrDefaultAsync<UserProfileDto>("dbo.usp_Auth_RegisterUser", new
        {
            PhoneNumber = phone,
            CountryCode = countryCode,
            Email = email,
            Username = username,
            PasswordHash = passwordHash,
            DisplayName = displayName,
            IsVerified = isVerified
        }, ct))!;

    public Task<LoginUserRow?> GetUserForLoginAsync(string identifier, CancellationToken ct) =>
        sql.QuerySingleOrDefaultAsync<LoginUserRow>("dbo.usp_Auth_GetUserForLogin", new { Identifier = identifier }, ct);

    public Task<Guid> CreateDeviceSessionAsync(Guid userId, Guid? existingDeviceId, string deviceName, byte platform, string appVersion, string refreshTokenHash, DateTime expiresAt, CancellationToken ct) =>
        sql.ExecuteScalarAsync<Guid>("dbo.usp_Auth_CreateDeviceSession", new
        {
            UserId = userId,
            DeviceId = existingDeviceId,
            DeviceName = deviceName,
            Platform = platform,
            AppVersion = appVersion,
            RefreshTokenHash = refreshTokenHash,
            ExpiresAt = expiresAt
        }, ct);

    public async Task<RotateTokenRow> RotateRefreshTokenAsync(string oldHash, string newHash, DateTime newExpiresAt, CancellationToken ct) =>
        (await sql.QuerySingleOrDefaultAsync<RotateTokenRow>("dbo.usp_Auth_RotateRefreshToken", new
        {
            OldTokenHash = oldHash,
            NewTokenHash = newHash,
            NewExpiresAt = newExpiresAt
        }, ct)) ?? new RotateTokenRow(false, "TOKEN_INVALID", null, null, null);

    public Task<IReadOnlyList<DeviceDto>> GetDevicesAsync(Guid userId, CancellationToken ct) =>
        sql.QueryAsync<DeviceDto>("dbo.usp_Auth_GetDevices", new { UserId = userId }, ct);

    public Task<int> RevokeDeviceAsync(Guid userId, Guid deviceId, CancellationToken ct) =>
        sql.ExecuteScalarAsync<int>("dbo.usp_Auth_RevokeDevice", new { UserId = userId, DeviceId = deviceId }, ct);
}

public interface IUserRepository
{
    Task<UserProfileDto?> GetByIdAsync(Guid viewerId, Guid targetId, CancellationToken ct);
    Task<UserProfileDto?> UpdateProfileAsync(Guid userId, string displayName, string username, string? about, CancellationToken ct);
    Task UpdateAvatarAsync(Guid userId, string? avatarUrl, string? thumbUrl, string? blurHash, CancellationToken ct);
    Task<bool> IsUsernameAvailableAsync(string username, Guid? excludeUserId, CancellationToken ct);
    Task<IReadOnlyList<UserSummaryDto>> SearchAsync(Guid viewerId, string query, int limit, CancellationToken ct);
    Task<IReadOnlyList<ContactDto>> SyncContactsAsync(Guid userId, IReadOnlyList<ContactHashItem> contacts, CancellationToken ct);
    Task<IReadOnlyList<ContactDto>> GetContactsAsync(Guid userId, CancellationToken ct);
    Task<PrivacySettingsDto?> GetPrivacyAsync(Guid userId, CancellationToken ct);
    Task<PrivacySettingsDto?> UpsertPrivacyAsync(Guid userId, UpdatePrivacyRequest req, CancellationToken ct);
}

public sealed class UserRepository(ISqlExecutor sql) : IUserRepository
{
    public Task<UserProfileDto?> GetByIdAsync(Guid viewerId, Guid targetId, CancellationToken ct) =>
        sql.QuerySingleOrDefaultAsync<UserProfileDto>("dbo.usp_Users_GetById", new { ViewerId = viewerId, TargetId = targetId }, ct);

    public Task<UserProfileDto?> UpdateProfileAsync(Guid userId, string displayName, string username, string? about, CancellationToken ct) =>
        sql.QuerySingleOrDefaultAsync<UserProfileDto>("dbo.usp_Users_UpdateProfile", new
        {
            UserId = userId,
            DisplayName = displayName,
            Username = username,
            About = about
        }, ct);

    public Task UpdateAvatarAsync(Guid userId, string? avatarUrl, string? thumbUrl, string? blurHash, CancellationToken ct) =>
        sql.ExecuteAsync("dbo.usp_Users_UpdateAvatar", new
        {
            UserId = userId,
            AvatarUrl = avatarUrl,
            AvatarThumbUrl = thumbUrl,
            AvatarBlurHash = blurHash
        }, ct);

    public Task<bool> IsUsernameAvailableAsync(string username, Guid? excludeUserId, CancellationToken ct) =>
        sql.ExecuteScalarAsync<bool>("dbo.usp_Users_CheckUsername", new { Username = username, ExcludeUserId = excludeUserId }, ct);

    public Task<IReadOnlyList<UserSummaryDto>> SearchAsync(Guid viewerId, string query, int limit, CancellationToken ct) =>
        sql.QueryAsync<UserSummaryDto>("dbo.usp_Users_Search", new { ViewerId = viewerId, Query = query, Limit = limit }, ct);

    public Task<IReadOnlyList<ContactDto>> SyncContactsAsync(Guid userId, IReadOnlyList<ContactHashItem> contacts, CancellationToken ct)
    {
        var table = new DataTable();
        table.Columns.Add("PhoneHash", typeof(string));
        table.Columns.Add("SavedName", typeof(string));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in contacts)
        {
            var normalized = c.PhoneHash.ToLowerInvariant();
            if (seen.Add(normalized))
                table.Rows.Add(normalized, c.SavedName.Trim());
        }

        var parms = new DynamicParameters();
        parms.Add("@UserId", userId);
        parms.Add("@Contacts", table.AsTableValuedParameter("dbo.udtt_ContactHashList"));
        return sql.QueryAsync<ContactDto>("dbo.usp_Contacts_SyncBatch", parms, ct);
    }

    public Task<IReadOnlyList<ContactDto>> GetContactsAsync(Guid userId, CancellationToken ct) =>
        sql.QueryAsync<ContactDto>("dbo.usp_Contacts_GetList", new { UserId = userId }, ct);

    public Task<PrivacySettingsDto?> GetPrivacyAsync(Guid userId, CancellationToken ct) =>
        sql.QuerySingleOrDefaultAsync<PrivacySettingsDto>("dbo.usp_Privacy_Get", new { UserId = userId }, ct);

    public Task<PrivacySettingsDto?> UpsertPrivacyAsync(Guid userId, UpdatePrivacyRequest req, CancellationToken ct) =>
        sql.QuerySingleOrDefaultAsync<PrivacySettingsDto>("dbo.usp_Privacy_Upsert", new
        {
            UserId = userId,
            req.LastSeenVisibility,
            req.OnlineVisibility,
            req.AvatarVisibility,
            req.AboutVisibility,
            req.GroupAddVisibility,
            req.ReadReceiptsEnabled,
            req.DefaultDisappearingSeconds,
            req.SilenceUnknownCallers,
            req.AlwaysRelayCalls,
            req.AntiScreenshotDefault,
            req.CelebrationSparklesEnabled
        }, ct);
}
