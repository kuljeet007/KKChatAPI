namespace KKChat_API.Models.DTOs;

public sealed record CreateDirectConversationRequest(Guid PeerUserId);

public sealed record UpdateConversationSettingsRequest(
    bool? IsPinned = null,
    bool? IsArchived = null,
    bool? IsLocked = null,
    bool? IsFavorite = null,
    DateTime? MutedUntil = null,
    bool ClearMute = false,
    string? DraftText = null,
    bool UpdateDraft = false,
    string? ThemeAccentOverride = null,
    string? WallpaperOverride = null);

public sealed record ConversationDto(
    Guid Id,
    byte Type,
    string Title,
    Guid? PeerUserId,
    string? PeerUsername,
    string? AvatarUrl,
    bool PeerIsOnline,
    DateTime? PeerLastSeenAt,
    bool IsPinned,
    bool IsArchived,
    bool IsLocked,
    bool IsFavorite,
    DateTime? MutedUntil,
    string? ThemeAccentOverride,
    string? WallpaperOverride,
    string? DraftText,
    int UnreadCount,
    long? LastReadMessageId,
    int? DisappearingSeconds,
    long? LastMessageId,
    DateTime? LastMessageAt,
    Guid? LastMessageSenderId,
    byte? LastMessageType,
    string? LastMessageBody,
    bool? LastMessageDeleted,
    byte LastMessageStatus = 0);

public sealed record SendMessageRequest(
    Guid ClientMessageId,
    Guid ConversationId,
    byte Type = 1,
    string? Body = null,
    string? MetadataJson = null,
    long? ReplyToMessageId = null,
    bool IsViewOnce = false,
    bool IsSilent = false);

public sealed record MessageDto(
    long Id,
    Guid ClientMessageId,
    Guid ConversationId,
    Guid SenderId,
    string SenderName,
    byte Type,
    string? Body,
    string? MetadataJson,
    long? ReplyToMessageId,
    string? ReplyPreviewBody,
    string? ReplyPreviewSender,
    bool IsViewOnce,
    bool IsSilent,
    bool IsEdited,
    DateTime? EditedAt,
    bool IsDeletedForEveryone,
    DateTime? ExpiresAt,
    DateTime CreatedAt,
    bool IsStarred,
    byte DeliveryStatus,
    string? ReactionsJson = null);

public sealed record MessageEditRequest(long MessageId, string NewBody);
public sealed record MessageDeleteRequest(long MessageId, bool ForEveryone);
public sealed record MessageReactionRequest(long MessageId, string Emoji);
public sealed record TypingRequest(Guid ConversationId, string Mode = "text"); // text | audio | stop
public sealed record MarkReadRequest(Guid ConversationId, long UpToMessageId);
public sealed record MarkDeliveredRequest(Guid ConversationId, long[] MessageIds);

public sealed record StarredMessageDto(
    long Id,
    Guid ConversationId,
    Guid SenderId,
    string SenderName,
    byte Type,
    string? Body,
    DateTime CreatedAt,
    DateTime StarredAt);

public sealed record SearchMessageDto(
    long Id,
    Guid ConversationId,
    Guid SenderId,
    string SenderName,
    byte Type,
    string? Body,
    DateTime CreatedAt);

public sealed record MessageActionResult(bool Ok, Guid? ConversationId, DateTime? EditedAt = null, string? Action = null);
public sealed record PinToggleResult(bool IsPinned, Guid ConversationId);
