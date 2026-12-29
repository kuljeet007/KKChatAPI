namespace KKChat_API.Repositories;

public sealed record AttachmentDto(
    Guid Id,
    long MessageId,
    string StorageKey,
    string Url,
    string? ThumbnailUrl,
    string MimeType,
    string? FileName,
    long FileSizeBytes,
    int? Width,
    int? Height,
    int? DurationMs,
    string? BlurHash,
    string? WaveformJson,
    string? ContentHashSha256,
    bool IsHd,
    bool IsEncrypted,
    DateTime? ViewedByRecipientAt,
    int SortOrder);

public sealed record SharedMediaItemDto(
    Guid Id,
    long MessageId,
    string StorageKey,
    string Url,
    string? ThumbnailUrl,
    string MimeType,
    string? FileName,
    long FileSizeBytes,
    int? Width,
    int? Height,
    int? DurationMs,
    string? BlurHash,
    string? WaveformJson,
    bool IsHd,
    DateTime CreatedAt,
    Guid SenderId);

public sealed record ViewOnceOpenResult(bool Allowed, string? StorageKey, Guid? ConversationId);

public sealed record UploadSessionDto(
    Guid Id,
    Guid UserId,
    string FileName,
    string MimeType,
    long TotalSizeBytes,
    int TotalChunks,
    int ReceivedChunks,
    string TempFolder,
    byte Status,
    string? FinalStorageKey,
    DateTime ExpiresAt);

public sealed record StickerFlatRow(
    Guid PackId,
    string Name,
    string Author,
    string? CoverUrl,
    Guid? StickerId,
    string? Url,
    string? EmojiTag,
    bool? IsAnimated);

public interface IMediaRepository
{
    Task<AttachmentDto> SaveAttachmentAsync(
        long messageId, string storageKey, string url, string? thumbnailUrl,
        string mimeType, string? fileName, long fileSizeBytes,
        int? width, int? height, int? durationMs, string? blurHash,
        string? waveformJson, string? contentHashSha256, bool isHd, bool isEncrypted, int sortOrder,
        CancellationToken ct);

    Task<IReadOnlyList<SharedMediaItemDto>> GetSharedMediaAsync(Guid userId, Guid conversationId, string mediaType, CancellationToken ct);
    Task<ViewOnceOpenResult> OpenViewOnceAsync(Guid userId, long messageId, CancellationToken ct);
    Task<UploadSessionDto> InitUploadSessionAsync(Guid userId, string fileName, string mimeType, long totalBytes, int totalChunks, string tempFolder, DateTime expiresAt, CancellationToken ct);
    Task<UploadSessionDto?> GetUploadSessionAsync(Guid uploadId, Guid userId, CancellationToken ct);
    Task CompleteUploadSessionAsync(Guid uploadId, Guid userId, string finalStorageKey, CancellationToken ct);
    Task<IReadOnlyList<StickerFlatRow>> GetStickerPacksAsync(CancellationToken ct);
}

public sealed class MediaRepository(ISqlExecutor sql) : IMediaRepository
{
    public async Task<AttachmentDto> SaveAttachmentAsync(
        long messageId, string storageKey, string url, string? thumbnailUrl,
        string mimeType, string? fileName, long fileSizeBytes,
        int? width, int? height, int? durationMs, string? blurHash,
        string? waveformJson, string? contentHashSha256, bool isHd, bool isEncrypted, int sortOrder,
        CancellationToken ct) =>
        (await sql.QuerySingleOrDefaultAsync<AttachmentDto>("dbo.usp_Media_SaveAttachment", new
        {
            MessageId = messageId,
            StorageKey = storageKey,
            Url = url,
            ThumbnailUrl = thumbnailUrl,
            MimeType = mimeType,
            FileName = fileName,
            FileSizeBytes = fileSizeBytes,
            Width = width,
            Height = height,
            DurationMs = durationMs,
            BlurHash = blurHash,
            WaveformJson = waveformJson,
            ContentHashSha256 = contentHashSha256,
            IsHd = isHd,
            IsEncrypted = isEncrypted,
            SortOrder = sortOrder
        }, ct))!;

    public Task<IReadOnlyList<SharedMediaItemDto>> GetSharedMediaAsync(Guid userId, Guid conversationId, string mediaType, CancellationToken ct) =>
        sql.QueryAsync<SharedMediaItemDto>("dbo.usp_Media_GetForConversation", new
        {
            UserId = userId,
            ConversationId = conversationId,
            MediaType = mediaType
        }, ct);

    public async Task<ViewOnceOpenResult> OpenViewOnceAsync(Guid userId, long messageId, CancellationToken ct) =>
        (await sql.QuerySingleOrDefaultAsync<ViewOnceOpenResult>("dbo.usp_Msg_OpenViewOnce", new { UserId = userId, MessageId = messageId }, ct))
        ?? new ViewOnceOpenResult(false, null, null);

    public async Task<UploadSessionDto> InitUploadSessionAsync(Guid userId, string fileName, string mimeType, long totalBytes, int totalChunks, string tempFolder, DateTime expiresAt, CancellationToken ct) =>
        (await sql.QuerySingleOrDefaultAsync<UploadSessionDto>("dbo.usp_Upload_InitSession", new
        {
            UserId = userId,
            FileName = fileName,
            MimeType = mimeType,
            TotalSizeBytes = totalBytes,
            TotalChunks = totalChunks,
            TempFolder = tempFolder,
            ExpiresAt = expiresAt
        }, ct))!;

    public Task<UploadSessionDto?> GetUploadSessionAsync(Guid uploadId, Guid userId, CancellationToken ct) =>
        sql.QuerySingleOrDefaultAsync<UploadSessionDto>("dbo.usp_Upload_GetSession", new { UploadId = uploadId, UserId = userId }, ct);

    public Task CompleteUploadSessionAsync(Guid uploadId, Guid userId, string finalStorageKey, CancellationToken ct) =>
        sql.ExecuteAsync("dbo.usp_Upload_CompleteSession", new { UploadId = uploadId, UserId = userId, FinalStorageKey = finalStorageKey }, ct);

    public Task<IReadOnlyList<StickerFlatRow>> GetStickerPacksAsync(CancellationToken ct) =>
        sql.QueryAsync<StickerFlatRow>("dbo.usp_Stickers_GetPacks", cancellationToken: ct);
}
