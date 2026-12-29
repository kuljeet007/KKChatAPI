-- ============================================================================
-- Phase 3 Media, View-Once, Chunked Upload & Sticker Stored Procedures
-- ============================================================================

CREATE OR ALTER PROCEDURE dbo.usp_Media_SaveAttachment
    @MessageId         BIGINT,
    @StorageKey        NVARCHAR(500),
    @Url               NVARCHAR(500),
    @ThumbnailUrl      NVARCHAR(500) = NULL,
    @MimeType          NVARCHAR(100),
    @FileName          NVARCHAR(255) = NULL,
    @FileSizeBytes     BIGINT,
    @Width             INT = NULL,
    @Height            INT = NULL,
    @DurationMs        INT = NULL,
    @BlurHash          NVARCHAR(100) = NULL,
    @WaveformJson      NVARCHAR(MAX) = NULL,
    @ContentHashSha256 CHAR(64) = NULL,
    @IsHd              BIT = 0,
    @IsEncrypted       BIT = 0,
    @SortOrder         INT = 0
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Id UNIQUEIDENTIFIER = NEWID();
    INSERT INTO dbo.MessageAttachments
        (Id, MessageId, StorageKey, Url, ThumbnailUrl, MimeType, FileName, FileSizeBytes, Width, Height, DurationMs, BlurHash, WaveformJson, ContentHashSha256, IsHd, IsEncrypted, SortOrder)
    VALUES
        (@Id, @MessageId, @StorageKey, @Url, @ThumbnailUrl, @MimeType, @FileName, @FileSizeBytes, @Width, @Height, @DurationMs, @BlurHash, @WaveformJson, @ContentHashSha256, @IsHd, @IsEncrypted, @SortOrder);

    SELECT Id, MessageId, StorageKey, Url, ThumbnailUrl, MimeType, FileName, FileSizeBytes, Width, Height, DurationMs, BlurHash, WaveformJson, ContentHashSha256, IsHd, IsEncrypted, ViewedByRecipientAt, SortOrder
    FROM dbo.MessageAttachments
    WHERE Id = @Id;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Media_GetForConversation
    @UserId         UNIQUEIDENTIFIER,
    @ConversationId UNIQUEIDENTIFIER,
    @MediaType      NVARCHAR(20) = N'image' -- image | video | audio | doc
AS
BEGIN
    SET NOCOUNT ON;

    IF NOT EXISTS (SELECT 1 FROM dbo.itvf_CanAccessConversation(@UserId, @ConversationId))
        RETURN;

    SELECT
        a.Id, a.MessageId, a.StorageKey, a.Url, a.ThumbnailUrl, a.MimeType,
        a.FileName, a.FileSizeBytes, a.Width, a.Height, a.DurationMs,
        a.BlurHash, a.WaveformJson, a.IsHd, m.CreatedAt, m.SenderId
    FROM dbo.MessageAttachments a
    INNER JOIN dbo.Messages m ON m.Id = a.MessageId
    WHERE m.ConversationId = @ConversationId
      AND m.IsDeletedForEveryone = 0
      AND m.IsViewOnce = 0
      AND NOT EXISTS (SELECT 1 FROM dbo.MessageHiddenForUsers h WHERE h.MessageId = m.Id AND h.UserId = @UserId)
      AND (
            (@MediaType = N'image' AND a.MimeType LIKE N'image/%')
         OR (@MediaType = N'video' AND a.MimeType LIKE N'video/%')
         OR (@MediaType = N'audio' AND a.MimeType LIKE N'audio/%')
         OR (@MediaType = N'doc'   AND a.MimeType NOT LIKE N'image/%' AND a.MimeType NOT LIKE N'video/%' AND a.MimeType NOT LIKE N'audio/%')
      )
    ORDER BY m.Id DESC, a.SortOrder ASC;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Msg_OpenViewOnce
    @UserId    UNIQUEIDENTIFIER,
    @MessageId BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @ConvId UNIQUEIDENTIFIER, @SenderId UNIQUEIDENTIFIER, @IsViewOnce BIT;

    BEGIN TRY
        BEGIN TRAN;

        SELECT @ConvId = ConversationId, @SenderId = SenderId, @IsViewOnce = IsViewOnce
        FROM dbo.Messages WITH (UPDLOCK, HOLDLOCK)
        WHERE Id = @MessageId;

        IF @ConvId IS NULL OR @IsViewOnce = 0 OR @SenderId = @UserId
           OR NOT EXISTS (SELECT 1 FROM dbo.itvf_CanAccessConversation(@UserId, @ConvId))
        BEGIN
            COMMIT;
            SELECT CAST(0 AS BIT) AS Allowed, CAST(NULL AS NVARCHAR(500)) AS StorageKey, CAST(NULL AS UNIQUEIDENTIFIER) AS ConversationId;
            RETURN;
        END;

        DECLARE @StorageKey NVARCHAR(500), @ViewedAt DATETIME2(3);
        SELECT TOP (1) @StorageKey = StorageKey, @ViewedAt = ViewedByRecipientAt
        FROM dbo.MessageAttachments WITH (UPDLOCK, HOLDLOCK)
        WHERE MessageId = @MessageId;

        IF @ViewedAt IS NOT NULL
        BEGIN
            COMMIT;
            SELECT CAST(0 AS BIT) AS Allowed, CAST(NULL AS NVARCHAR(500)) AS StorageKey, @ConvId AS ConversationId;
            RETURN;
        END;

        UPDATE dbo.MessageAttachments
        SET ViewedByRecipientAt = @Now
        WHERE MessageId = @MessageId;

        UPDATE dbo.Messages
        SET UpdatedAt = @Now
        WHERE Id = @MessageId;

        COMMIT;
        SELECT CAST(1 AS BIT) AS Allowed, @StorageKey AS StorageKey, @ConvId AS ConversationId;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Upload_InitSession
    @UserId         UNIQUEIDENTIFIER,
    @FileName       NVARCHAR(255),
    @MimeType       NVARCHAR(100),
    @TotalSizeBytes BIGINT,
    @TotalChunks    INT,
    @TempFolder     NVARCHAR(300),
    @ExpiresAt      DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Id UNIQUEIDENTIFIER = NEWID();
    INSERT INTO dbo.UploadSessions (Id, UserId, FileName, MimeType, TotalSizeBytes, TotalChunks, TempFolder, ExpiresAt)
    VALUES (@Id, @UserId, @FileName, @MimeType, @TotalSizeBytes, @TotalChunks, @TempFolder, @ExpiresAt);

    SELECT Id, UserId, FileName, MimeType, TotalSizeBytes, TotalChunks, ReceivedChunks, TempFolder, Status, FinalStorageKey, ExpiresAt
    FROM dbo.UploadSessions WHERE Id = @Id;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Upload_GetSession
    @UploadId UNIQUEIDENTIFIER,
    @UserId   UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Id, UserId, FileName, MimeType, TotalSizeBytes, TotalChunks, ReceivedChunks, TempFolder, Status, FinalStorageKey, ExpiresAt
    FROM dbo.UploadSessions
    WHERE Id = @UploadId AND UserId = @UserId;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Upload_CompleteSession
    @UploadId        UNIQUEIDENTIFIER,
    @UserId          UNIQUEIDENTIFIER,
    @FinalStorageKey NVARCHAR(500)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.UploadSessions
    SET Status = 2, FinalStorageKey = @FinalStorageKey, ReceivedChunks = TotalChunks
    WHERE Id = @UploadId AND UserId = @UserId;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Stickers_GetPacks
AS
BEGIN
    SET NOCOUNT ON;
    SELECT p.Id AS PackId, p.Name, p.Author, p.CoverUrl, s.Id AS StickerId, s.Url, s.EmojiTag, s.IsAnimated
    FROM dbo.StickerPacks p
    LEFT JOIN dbo.Stickers s ON s.PackId = p.Id
    ORDER BY p.SortOrder ASC, s.SortOrder ASC;
END;
GO
