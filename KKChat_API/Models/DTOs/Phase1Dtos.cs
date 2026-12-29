namespace KKChat_API.Models.DTOs;

// ---- Auth DTOs ----
public sealed record SendOtpRequest(string Target, byte Purpose = 1); // Phone or email, 1=Login
public sealed record SendOtpResponse(bool Sent, int ExpiresInSeconds, string? DevCodeHint);

public sealed record VerifyOtpRequest(
    string Target,
    string Code,
    string DeviceName,
    byte Platform = 1, // 1=Android, 2=iOS, 3=Web
    string AppVersion = "1.0.0",
    Guid? ExistingDeviceId = null);

public sealed record RegisterRequest(
    string DisplayName,
    string Username,
    string? Email,
    string? PhoneNumber,
    string? CountryCode,
    string Password,
    string DeviceName,
    byte Platform = 1,
    string AppVersion = "1.0.0");

public sealed record LoginRequest(
    string Identifier, // email, @username, or phone
    string Password,
    string DeviceName,
    byte Platform = 1,
    string AppVersion = "1.0.0",
    Guid? ExistingDeviceId = null);

public sealed record RefreshTokenRequest(string RefreshToken);

public sealed record AuthSessionResponse(
    string AccessToken,
    int AccessTokenExpiresInSeconds,
    string RefreshToken,
    Guid DeviceId,
    bool IsNewUser,
    UserProfileDto User);

public sealed record DeviceDto(
    Guid Id,
    string DeviceName,
    byte Platform,
    string AppVersion,
    byte PushEngine,
    DateTime LastActiveAt,
    DateTime CreatedAt);

// ---- User & Profile DTOs ----
public sealed record UserProfileDto(
    Guid Id,
    string Username,
    string DisplayName,
    string? PhoneNumber,
    string? Email,
    string? About,
    string? AvatarUrl,
    string? AvatarThumbUrl,
    string? AvatarBlurHash,
    bool IsOnline,
    DateTime? LastSeenAt,
    bool IsVerified,
    DateTime CreatedAt);

public sealed record UpdateProfileRequest(string DisplayName, string Username, string? About);

public sealed record UsernameCheckResponse(string Username, bool IsAvailable);

public sealed record UserSummaryDto(
    Guid Id,
    string Username,
    string DisplayName,
    string? About,
    string? AvatarThumbUrl,
    string? AvatarBlurHash,
    bool IsOnline,
    bool IsVerified);

// ---- Contacts DTOs ----
public sealed record ContactHashItem(string PhoneHash, string SavedName);
public sealed record SyncContactsRequest(IReadOnlyList<ContactHashItem> Contacts);

public sealed record ContactDto(
    Guid UserId,
    string SavedName,
    bool IsFavorite,
    string Username,
    string DisplayName,
    string? About,
    string? AvatarThumbUrl,
    string? AvatarBlurHash,
    bool IsOnline,
    DateTime? LastSeenAt);

// ---- Privacy DTOs ----
public sealed record PrivacySettingsDto(
    Guid UserId,
    byte LastSeenVisibility,
    byte OnlineVisibility,
    byte AvatarVisibility,
    byte AboutVisibility,
    byte GroupAddVisibility,
    bool ReadReceiptsEnabled,
    int? DefaultDisappearingSeconds,
    bool SilenceUnknownCallers,
    bool AlwaysRelayCalls,
    bool AntiScreenshotDefault,
    bool CelebrationSparklesEnabled,
    DateTime UpdatedAt);

public sealed record UpdatePrivacyRequest(
    byte LastSeenVisibility,
    byte OnlineVisibility,
    byte AvatarVisibility,
    byte AboutVisibility,
    byte GroupAddVisibility,
    bool ReadReceiptsEnabled,
    int? DefaultDisappearingSeconds,
    bool SilenceUnknownCallers,
    bool AlwaysRelayCalls,
    bool AntiScreenshotDefault,
    bool CelebrationSparklesEnabled);
