-- ============================================================================
-- Phase 2 Core 1-to-1 Messaging Stored Procedures
-- Strict: SET NOCOUNT ON, XACT_ABORT ON, Idempotency, Keyset Cursors, UTC
-- ============================================================================

CREATE OR ALTER PROCEDURE dbo.usp_Conv_GetOrCreateDirect
    @UserId     UNIQUEIDENTIFIER,
    @PeerUserId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @UserId = @PeerUserId
    BEGIN
        EXEC dbo.usp_Conv_GetOrCreateSelf @UserId = @UserId;
        RETURN;
    END;

    DECLARE @DirectKey NVARCHAR(80) = dbo.fn_BuildDirectKey(@UserId, @PeerUserId);
    DECLARE @ConvId UNIQUEIDENTIFIER;
    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();

    BEGIN TRY
        BEGIN TRAN;

        SELECT @ConvId = Id FROM dbo.Conversations WITH (UPDLOCK, HOLDLOCK)
        WHERE DirectKey = @DirectKey AND IsDeleted = 0;

        IF @ConvId IS NULL
        BEGIN
            SET @ConvId = NEWID();
            INSERT INTO dbo.Conversations (Id, Type, DirectKey, CreatedBy, CreatedAt, UpdatedAt)
            VALUES (@ConvId, 1, @DirectKey, @UserId, @Now, @Now);

            INSERT INTO dbo.ConversationParticipants (ConversationId, UserId, Role, JoinedAt)
            VALUES (@ConvId, @UserId, 1, @Now), (@ConvId, @PeerUserId, 1, @Now);
        END;

        COMMIT;

        EXEC dbo.usp_Conv_GetByIdForUser @UserId = @UserId, @ConversationId = @ConvId;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Conv_GetOrCreateSelf
    @UserId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @DirectKey NVARCHAR(80) = N'self:' + CONVERT(NVARCHAR(36), @UserId);
    DECLARE @ConvId UNIQUEIDENTIFIER;
    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();

    BEGIN TRY
        BEGIN TRAN;

        SELECT @ConvId = Id FROM dbo.Conversations WITH (UPDLOCK, HOLDLOCK)
        WHERE DirectKey = @DirectKey AND IsDeleted = 0;

        IF @ConvId IS NULL
        BEGIN
            SET @ConvId = NEWID();
            INSERT INTO dbo.Conversations (Id, Type, DirectKey, Title, CreatedBy, CreatedAt, UpdatedAt)
            VALUES (@ConvId, 3, @DirectKey, N'Saved Notes', @UserId, @Now, @Now);

            INSERT INTO dbo.ConversationParticipants (ConversationId, UserId, Role, IsPinned, JoinedAt)
            VALUES (@ConvId, @UserId, 3, 0, @Now);
        END;

        COMMIT;

        EXEC dbo.usp_Conv_GetByIdForUser @UserId = @UserId, @ConversationId = @ConvId;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Conv_GetByIdForUser
    @UserId         UNIQUEIDENTIFIER,
    @ConversationId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        c.Id,
        c.Type,
        Title = CASE
            WHEN c.Type = 1 THEN COALESCE(ct.SavedName, peer.DisplayName)
            WHEN c.Type = 3 THEN N'Saved Notes'
            ELSE c.Title
        END,
        PeerUserId = CASE WHEN c.Type = 1 THEN peer.Id ELSE NULL END,
        PeerUsername = CASE WHEN c.Type = 1 THEN peer.Username ELSE NULL END,
        AvatarUrl = CASE
            WHEN c.Type = 1 AND priv.CanSeeAvatar = 1 THEN peer.AvatarThumbUrl
            WHEN c.Type = 2 THEN c.AvatarUrl
            ELSE NULL
        END,
        PeerIsOnline = CAST(CASE WHEN c.Type = 1 AND priv.CanSeeLastSeen = 1 THEN peer.IsOnline ELSE 0 END AS BIT),
        PeerLastSeenAt = CASE WHEN c.Type = 1 AND priv.CanSeeLastSeen = 1 THEN peer.LastSeenAt ELSE NULL END,
        cp.IsPinned,
        cp.IsArchived,
        cp.IsLocked,
        cp.IsFavorite,
        cp.MutedUntil,
        cp.ThemeAccentOverride,
        cp.WallpaperOverride,
        cp.DraftText,
        cp.UnreadCount,
        cp.LastReadMessageId,
        c.DisappearingSeconds,
        c.LastMessageId,
        c.LastMessageAt,
        lm.SenderId AS LastMessageSenderId,
        lm.Type AS LastMessageType,
        LastMessageBody = CASE WHEN lm.IsDeletedForEveryone = 1 THEN N'This message was deleted' ELSE lm.Body END,
        lm.IsDeletedForEveryone AS LastMessageDeleted
    FROM dbo.ConversationParticipants cp
    INNER JOIN dbo.Conversations c ON c.Id = cp.ConversationId AND c.IsDeleted = 0
    OUTER APPLY (
        SELECT TOP (1) p2.UserId
        FROM dbo.ConversationParticipants p2
        WHERE p2.ConversationId = c.Id AND p2.UserId <> @UserId AND c.Type = 1
    ) peerLink
    LEFT JOIN dbo.Users peer ON peer.Id = peerLink.UserId
    LEFT JOIN dbo.UserContacts ct ON ct.UserId = @UserId AND ct.ContactUserId = peer.Id
    OUTER APPLY dbo.itvf_GetEffectivePrivacy(@UserId, peer.Id) priv
    LEFT JOIN dbo.Messages lm ON lm.Id = c.LastMessageId
    WHERE cp.UserId = @UserId
      AND cp.ConversationId = @ConversationId
      AND cp.LeftAt IS NULL;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Conv_GetListForUser
    @UserId UNIQUEIDENTIFIER,
    @Filter NVARCHAR(20) = N'all' -- all | unread | favorites | groups | archived
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        c.Id,
        c.Type,
        Title = CASE
            WHEN c.Type = 1 THEN COALESCE(ct.SavedName, peer.DisplayName)
            WHEN c.Type = 3 THEN N'Saved Notes'
            ELSE c.Title
        END,
        PeerUserId = CASE WHEN c.Type = 1 THEN peer.Id ELSE NULL END,
        PeerUsername = CASE WHEN c.Type = 1 THEN peer.Username ELSE NULL END,
        AvatarUrl = CASE
            WHEN c.Type = 1 AND priv.CanSeeAvatar = 1 THEN peer.AvatarThumbUrl
            WHEN c.Type = 2 THEN c.AvatarUrl
            ELSE NULL
        END,
        PeerIsOnline = CAST(CASE WHEN c.Type = 1 AND priv.CanSeeLastSeen = 1 THEN peer.IsOnline ELSE 0 END AS BIT),
        PeerLastSeenAt = CASE WHEN c.Type = 1 AND priv.CanSeeLastSeen = 1 THEN peer.LastSeenAt ELSE NULL END,
        cp.IsPinned,
        cp.IsArchived,
        cp.IsLocked,
        cp.IsFavorite,
        cp.MutedUntil,
        cp.ThemeAccentOverride,
        cp.WallpaperOverride,
        cp.DraftText,
        cp.UnreadCount,
        cp.LastReadMessageId,
        c.DisappearingSeconds,
        c.LastMessageId,
        c.LastMessageAt,
        lm.SenderId AS LastMessageSenderId,
        lm.Type AS LastMessageType,
        LastMessageBody = CASE WHEN lm.IsDeletedForEveryone = 1 THEN N'This message was deleted' ELSE lm.Body END,
        lm.IsDeletedForEveryone AS LastMessageDeleted,
        LastMessageStatus = CAST(CASE
            WHEN lm.Id IS NULL OR lm.SenderId <> @UserId THEN 0
            WHEN EXISTS (SELECT 1 FROM dbo.MessageReceipts r WHERE r.MessageId = lm.Id AND r.UserId <> @UserId AND r.ReadAt IS NOT NULL) THEN 3
            WHEN EXISTS (SELECT 1 FROM dbo.MessageReceipts r WHERE r.MessageId = lm.Id AND r.UserId <> @UserId AND r.DeliveredAt IS NOT NULL) THEN 2
            ELSE 1
        END AS TINYINT)
    FROM dbo.ConversationParticipants cp
    INNER JOIN dbo.Conversations c ON c.Id = cp.ConversationId AND c.IsDeleted = 0
    OUTER APPLY (
        SELECT TOP (1) p2.UserId
        FROM dbo.ConversationParticipants p2
        WHERE p2.ConversationId = c.Id AND p2.UserId <> @UserId AND c.Type = 1
    ) peerLink
    LEFT JOIN dbo.Users peer ON peer.Id = peerLink.UserId
    LEFT JOIN dbo.UserContacts ct ON ct.UserId = @UserId AND ct.ContactUserId = peer.Id
    OUTER APPLY dbo.itvf_GetEffectivePrivacy(@UserId, peer.Id) priv
    LEFT JOIN dbo.Messages lm ON lm.Id = c.LastMessageId
    WHERE cp.UserId = @UserId
      AND cp.LeftAt IS NULL
      AND (
            (@Filter = N'archived' AND cp.IsArchived = 1)
         OR (@Filter <> N'archived' AND cp.IsArchived = 0 AND cp.IsLocked = 0)
      )
      AND (@Filter <> N'unread' OR cp.UnreadCount > 0)
      AND (@Filter <> N'favorites' OR cp.IsFavorite = 1)
      AND (@Filter <> N'groups' OR c.Type = 2)
    ORDER BY
        cp.IsPinned DESC,
        COALESCE(c.LastMessageAt, c.CreatedAt) DESC;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Conv_UpdateParticipantSettings
    @UserId              UNIQUEIDENTIFIER,
    @ConversationId      UNIQUEIDENTIFIER,
    @IsPinned            BIT = NULL,
    @IsArchived          BIT = NULL,
    @IsLocked            BIT = NULL,
    @IsFavorite          BIT = NULL,
    @MutedUntil          DATETIME2(3) = NULL,
    @ClearMute           BIT = 0,
    @DraftText           NVARCHAR(MAX) = NULL,
    @UpdateDraft         BIT = 0,
    @ThemeAccentOverride NVARCHAR(32) = NULL,
    @WallpaperOverride   NVARCHAR(300) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    UPDATE dbo.ConversationParticipants
    SET
        IsPinned            = COALESCE(@IsPinned, IsPinned),
        IsArchived          = COALESCE(@IsArchived, IsArchived),
        IsLocked            = COALESCE(@IsLocked, IsLocked),
        IsFavorite          = COALESCE(@IsFavorite, IsFavorite),
        MutedUntil          = CASE WHEN @ClearMute = 1 THEN NULL WHEN @MutedUntil IS NOT NULL THEN @MutedUntil ELSE MutedUntil END,
        DraftText           = CASE WHEN @UpdateDraft = 1 THEN @DraftText ELSE DraftText END,
        ThemeAccentOverride = COALESCE(@ThemeAccentOverride, ThemeAccentOverride),
        WallpaperOverride   = COALESCE(@WallpaperOverride, WallpaperOverride)
    WHERE UserId = @UserId AND ConversationId = @ConversationId AND LeftAt IS NULL;

    EXEC dbo.usp_Conv_GetByIdForUser @UserId = @UserId, @ConversationId = @ConversationId;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Conv_ClearForUser
    @UserId         UNIQUEIDENTIFIER,
    @ConversationId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @MaxId BIGINT = (SELECT MAX(Id) FROM dbo.Messages WHERE ConversationId = @ConversationId);
    UPDATE dbo.ConversationParticipants
    SET ClearedBeforeMessageId = @MaxId, UnreadCount = 0
    WHERE UserId = @UserId AND ConversationId = @ConversationId;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Msg_Send
    @ClientMessageId  UNIQUEIDENTIFIER,
    @ConversationId   UNIQUEIDENTIFIER,
    @SenderId         UNIQUEIDENTIFIER,
    @Type             TINYINT = 1,
    @Body             NVARCHAR(MAX) = NULL,
    @MetadataJson     NVARCHAR(MAX) = NULL,
    @ReplyToMessageId BIGINT = NULL,
    @IsViewOnce       BIT = 0,
    @IsSilent         BIT = 0
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF NOT EXISTS (SELECT 1 FROM dbo.itvf_CanAccessConversation(@SenderId, @ConversationId))
    BEGIN
        THROW 50403, 'FORBIDDEN_CONVERSATION', 1;
    END;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @MessageId BIGINT;
    DECLARE @Disappearing INT;

    BEGIN TRY
        BEGIN TRAN;

        -- Idempotency check: retry with same ClientMessageId returns existing message!
        SELECT @MessageId = Id
        FROM dbo.Messages WITH (UPDLOCK, HOLDLOCK)
        WHERE SenderId = @SenderId AND ClientMessageId = @ClientMessageId;

        IF @MessageId IS NULL
        BEGIN
            SELECT @Disappearing = DisappearingSeconds FROM dbo.Conversations WHERE Id = @ConversationId;

            INSERT INTO dbo.Messages
                (ClientMessageId, ConversationId, SenderId, Type, Body, MetadataJson, ReplyToMessageId, IsViewOnce, IsSilent, ExpiresAt, CreatedAt, UpdatedAt)
            VALUES
                (@ClientMessageId, @ConversationId, @SenderId, @Type, @Body, @MetadataJson, @ReplyToMessageId, @IsViewOnce, @IsSilent,
                 CASE WHEN @Disappearing IS NOT NULL AND @Disappearing > 0 THEN DATEADD(SECOND, @Disappearing, @Now) ELSE NULL END,
                 @Now, @Now);

            SET @MessageId = SCOPE_IDENTITY();

            UPDATE dbo.Conversations
            SET LastMessageId = @MessageId, LastMessageAt = @Now, UpdatedAt = @Now
            WHERE Id = @ConversationId;

            -- Increment unread for all other active participants
            UPDATE dbo.ConversationParticipants
            SET UnreadCount = UnreadCount + 1
            WHERE ConversationId = @ConversationId
              AND UserId <> @SenderId
              AND LeftAt IS NULL;

            -- Clear sender draft when sending a message
            UPDATE dbo.ConversationParticipants
            SET DraftText = NULL
            WHERE ConversationId = @ConversationId AND UserId = @SenderId;
        END;

        COMMIT;

        SELECT
            m.Id, m.ClientMessageId, m.ConversationId, m.SenderId,
            u.DisplayName AS SenderName, m.Type,
            Body = CASE WHEN m.IsDeletedForEveryone = 1 THEN N'This message was deleted' ELSE m.Body END,
            m.MetadataJson, m.ReplyToMessageId,
            rm.Body AS ReplyPreviewBody,
            ru.DisplayName AS ReplyPreviewSender,
            m.IsViewOnce, m.IsSilent, m.IsEdited, m.EditedAt,
            m.IsDeletedForEveryone, m.ExpiresAt, m.CreatedAt,
            CAST(0 AS BIT) AS IsStarred,
            DeliveryStatus = CAST(CASE
                WHEN EXISTS (SELECT 1 FROM dbo.MessageReceipts r WHERE r.MessageId = m.Id AND r.UserId <> m.SenderId AND r.ReadAt IS NOT NULL) THEN 3
                WHEN EXISTS (SELECT 1 FROM dbo.MessageReceipts r WHERE r.MessageId = m.Id AND r.UserId <> m.SenderId AND r.DeliveredAt IS NOT NULL) THEN 2
                ELSE 1
            END AS TINYINT)
        FROM dbo.Messages m
        INNER JOIN dbo.Users u ON u.Id = m.SenderId
        LEFT JOIN dbo.Messages rm ON rm.Id = m.ReplyToMessageId
        LEFT JOIN dbo.Users ru ON ru.Id = rm.SenderId
        WHERE m.Id = @MessageId;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Msg_GetPage
    @UserId         UNIQUEIDENTIFIER,
    @ConversationId UNIQUEIDENTIFIER,
    @BeforeId       BIGINT = NULL,
    @Limit          INT = 40
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @ClearedBefore BIGINT;
    SELECT @ClearedBefore = ClearedBeforeMessageId
    FROM dbo.ConversationParticipants
    WHERE UserId = @UserId AND ConversationId = @ConversationId AND LeftAt IS NULL;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();

    SELECT TOP (@Limit)
        m.Id, m.ClientMessageId, m.ConversationId, m.SenderId,
        u.DisplayName AS SenderName, m.Type,
        Body = CASE WHEN m.IsDeletedForEveryone = 1 THEN N'This message was deleted' ELSE m.Body END,
        m.MetadataJson, m.ReplyToMessageId,
        rm.Body AS ReplyPreviewBody,
        ru.DisplayName AS ReplyPreviewSender,
        m.IsViewOnce, m.IsSilent, m.IsEdited, m.EditedAt,
        m.IsDeletedForEveryone, m.ExpiresAt, m.CreatedAt,
        IsStarred = CAST(CASE WHEN sm.MessageId IS NOT NULL THEN 1 ELSE 0 END AS BIT),
        DeliveryStatus = CAST(CASE
            WHEN m.SenderId <> @UserId THEN 0
            WHEN EXISTS (SELECT 1 FROM dbo.MessageReceipts r WHERE r.MessageId = m.Id AND r.UserId <> @UserId AND r.ReadAt IS NOT NULL) THEN 3
            WHEN EXISTS (SELECT 1 FROM dbo.MessageReceipts r WHERE r.MessageId = m.Id AND r.UserId <> @UserId AND r.DeliveredAt IS NOT NULL) THEN 2
            ELSE 1
        END AS TINYINT),
        ReactionsJson = (
            SELECT r.UserId, r.Emoji
            FROM dbo.MessageReactions r
            WHERE r.MessageId = m.Id
            FOR JSON PATH
        )
    FROM dbo.Messages m
    INNER JOIN dbo.Users u ON u.Id = m.SenderId
    LEFT JOIN dbo.Messages rm ON rm.Id = m.ReplyToMessageId
    LEFT JOIN dbo.Users ru ON ru.Id = rm.SenderId
    LEFT JOIN dbo.StarredMessages sm ON sm.UserId = @UserId AND sm.MessageId = m.Id
    WHERE m.ConversationId = @ConversationId
      AND (@BeforeId IS NULL OR m.Id < @BeforeId)
      AND (@ClearedBefore IS NULL OR m.Id > @ClearedBefore)
      AND (m.ExpiresAt IS NULL OR m.ExpiresAt > @Now)
      AND NOT EXISTS (SELECT 1 FROM dbo.MessageHiddenForUsers h WHERE h.MessageId = m.Id AND h.UserId = @UserId)
    ORDER BY m.Id DESC;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Msg_MarkDeliveredBatch
    @UserId     UNIQUEIDENTIFIER,
    @MessageIds dbo.udtt_BigIntList READONLY
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();

    MERGE dbo.MessageReceipts AS target
    USING (
        SELECT m.Id AS MessageId
        FROM @MessageIds ids
        INNER JOIN dbo.Messages m ON m.Id = ids.ItemId AND m.SenderId <> @UserId
    ) AS src
    ON target.MessageId = src.MessageId AND target.UserId = @UserId
    WHEN MATCHED AND target.DeliveredAt IS NULL THEN
        UPDATE SET DeliveredAt = @Now
    WHEN NOT MATCHED THEN
        INSERT (MessageId, UserId, DeliveredAt) VALUES (src.MessageId, @UserId, @Now);
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Msg_MarkReadUpTo
    @UserId         UNIQUEIDENTIFIER,
    @ConversationId UNIQUEIDENTIFIER,
    @UpToMessageId  BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();

    BEGIN TRY
        BEGIN TRAN;

        UPDATE dbo.ConversationParticipants
        SET LastReadMessageId = CASE WHEN ISNULL(LastReadMessageId, 0) < @UpToMessageId THEN @UpToMessageId ELSE LastReadMessageId END,
            LastDeliveredMessageId = CASE WHEN ISNULL(LastDeliveredMessageId, 0) < @UpToMessageId THEN @UpToMessageId ELSE LastDeliveredMessageId END,
            UnreadCount = 0
        WHERE UserId = @UserId AND ConversationId = @ConversationId AND LeftAt IS NULL;

        MERGE dbo.MessageReceipts AS target
        USING (
            SELECT m.Id AS MessageId
            FROM dbo.Messages m
            WHERE m.ConversationId = @ConversationId
              AND m.Id <= @UpToMessageId
              AND m.SenderId <> @UserId
              AND NOT EXISTS (SELECT 1 FROM dbo.MessageReceipts r WHERE r.MessageId = m.Id AND r.UserId = @UserId AND r.ReadAt IS NOT NULL)
        ) AS src
        ON target.MessageId = src.MessageId AND target.UserId = @UserId
        WHEN MATCHED THEN
            UPDATE SET DeliveredAt = COALESCE(target.DeliveredAt, @Now), ReadAt = @Now
        WHEN NOT MATCHED THEN
            INSERT (MessageId, UserId, DeliveredAt, ReadAt) VALUES (src.MessageId, @UserId, @Now, @Now);

        COMMIT;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Msg_Edit
    @UserId    UNIQUEIDENTIFIER,
    @MessageId BIGINT,
    @NewBody   NVARCHAR(MAX)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @ConvId UNIQUEIDENTIFIER, @SenderId UNIQUEIDENTIFIER, @CreatedAt DATETIME2(3), @Del BIT;

    SELECT @ConvId = ConversationId, @SenderId = SenderId, @CreatedAt = CreatedAt, @Del = IsDeletedForEveryone
    FROM dbo.Messages WHERE Id = @MessageId;

    IF @ConvId IS NULL OR @SenderId <> @UserId OR @Del = 1 OR DATEDIFF(MINUTE, @CreatedAt, @Now) > 15
    BEGIN
        SELECT CAST(0 AS BIT) AS Ok, CAST(NULL AS UNIQUEIDENTIFIER) AS ConversationId, @Now AS EditedAt;
        RETURN;
    END;

    UPDATE dbo.Messages
    SET Body = @NewBody, IsEdited = 1, EditedAt = @Now, UpdatedAt = @Now
    WHERE Id = @MessageId;

    SELECT CAST(1 AS BIT) AS Ok, @ConvId AS ConversationId, @Now AS EditedAt;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Msg_Delete
    @UserId    UNIQUEIDENTIFIER,
    @MessageId BIGINT,
    @ForAll    BIT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @ConvId UNIQUEIDENTIFIER, @SenderId UNIQUEIDENTIFIER, @CreatedAt DATETIME2(3);

    SELECT @ConvId = ConversationId, @SenderId = SenderId, @CreatedAt = CreatedAt
    FROM dbo.Messages WHERE Id = @MessageId;

    IF @ConvId IS NULL
    BEGIN
        SELECT CAST(0 AS BIT) AS Ok, CAST(NULL AS UNIQUEIDENTIFIER) AS ConversationId;
        RETURN;
    END;

    IF @ForAll = 1
    BEGIN
        IF @SenderId <> @UserId OR DATEDIFF(HOUR, @CreatedAt, @Now) > 48
        BEGIN
            SELECT CAST(0 AS BIT) AS Ok, @ConvId AS ConversationId;
            RETURN;
        END;

        UPDATE dbo.Messages
        SET IsDeletedForEveryone = 1, Body = NULL, MetadataJson = NULL, DeletedForEveryoneAt = @Now, UpdatedAt = @Now
        WHERE Id = @MessageId;
    END
    ELSE
    BEGIN
        MERGE dbo.MessageHiddenForUsers AS target
        USING (SELECT @MessageId AS MessageId, @UserId AS UserId) AS src
        ON target.MessageId = src.MessageId AND target.UserId = src.UserId
        WHEN NOT MATCHED THEN INSERT (MessageId, UserId, HiddenAt) VALUES (src.MessageId, src.UserId, @Now);
    END;

    SELECT CAST(1 AS BIT) AS Ok, @ConvId AS ConversationId;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Msg_ToggleReaction
    @UserId    UNIQUEIDENTIFIER,
    @MessageId BIGINT,
    @Emoji     NVARCHAR(16)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @ConvId UNIQUEIDENTIFIER = (SELECT ConversationId FROM dbo.Messages WHERE Id = @MessageId);
    IF @ConvId IS NULL OR NOT EXISTS (SELECT 1 FROM dbo.itvf_CanAccessConversation(@UserId, @ConvId))
    BEGIN
        SELECT CAST(0 AS BIT) AS Ok, CAST(NULL AS UNIQUEIDENTIFIER) AS ConversationId, N'none' AS Action;
        RETURN;
    END;

    DECLARE @Existing NVARCHAR(16) = (SELECT Emoji FROM dbo.MessageReactions WHERE MessageId = @MessageId AND UserId = @UserId);
    DECLARE @Action NVARCHAR(16);

    IF @Existing = @Emoji
    BEGIN
        DELETE FROM dbo.MessageReactions WHERE MessageId = @MessageId AND UserId = @UserId;
        SET @Action = N'removed';
    END
    ELSE IF @Existing IS NULL
    BEGIN
        INSERT INTO dbo.MessageReactions (MessageId, UserId, Emoji) VALUES (@MessageId, @UserId, @Emoji);
        SET @Action = N'added';
    END
    ELSE
    BEGIN
        UPDATE dbo.MessageReactions SET Emoji = @Emoji, CreatedAt = SYSUTCDATETIME() WHERE MessageId = @MessageId AND UserId = @UserId;
        SET @Action = N'updated';
    END;

    UPDATE dbo.Messages SET UpdatedAt = SYSUTCDATETIME() WHERE Id = @MessageId;
    SELECT CAST(1 AS BIT) AS Ok, @ConvId AS ConversationId, @Action AS Action;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Msg_StarToggle
    @UserId    UNIQUEIDENTIFIER,
    @MessageId BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @ConvId UNIQUEIDENTIFIER = (SELECT ConversationId FROM dbo.Messages WHERE Id = @MessageId);
    IF @ConvId IS NULL RETURN;

    IF EXISTS (SELECT 1 FROM dbo.StarredMessages WHERE UserId = @UserId AND MessageId = @MessageId)
    BEGIN
        DELETE FROM dbo.StarredMessages WHERE UserId = @UserId AND MessageId = @MessageId;
        SELECT CAST(0 AS BIT) AS IsStarred;
    END
    ELSE
    BEGIN
        INSERT INTO dbo.StarredMessages (UserId, MessageId, ConversationId) VALUES (@UserId, @MessageId, @ConvId);
        SELECT CAST(1 AS BIT) AS IsStarred;
    END;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Msg_PinToggle
    @UserId    UNIQUEIDENTIFIER,
    @MessageId BIGINT,
    @Hours     INT = 168 -- 7 days default
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @ConvId UNIQUEIDENTIFIER = (SELECT ConversationId FROM dbo.Messages WHERE Id = @MessageId);
    IF @ConvId IS NULL OR NOT EXISTS (SELECT 1 FROM dbo.itvf_CanAccessConversation(@UserId, @ConvId)) RETURN;

    IF EXISTS (SELECT 1 FROM dbo.PinnedMessages WHERE ConversationId = @ConvId AND MessageId = @MessageId)
    BEGIN
        DELETE FROM dbo.PinnedMessages WHERE ConversationId = @ConvId AND MessageId = @MessageId;
        SELECT CAST(0 AS BIT) AS IsPinned, @ConvId AS ConversationId;
    END
    ELSE
    BEGIN
        INSERT INTO dbo.PinnedMessages (ConversationId, MessageId, PinnedBy, ExpiresAt)
        VALUES (@ConvId, @MessageId, @UserId, DATEADD(HOUR, @Hours, SYSUTCDATETIME()));
        SELECT CAST(1 AS BIT) AS IsPinned, @ConvId AS ConversationId;
    END;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Msg_GetStarred
    @UserId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SELECT m.Id, m.ConversationId, m.SenderId, u.DisplayName AS SenderName, m.Type, m.Body, m.CreatedAt, s.StarredAt
    FROM dbo.StarredMessages s
    INNER JOIN dbo.Messages m ON m.Id = s.MessageId AND m.IsDeletedForEveryone = 0
    INNER JOIN dbo.Users u ON u.Id = m.SenderId
    WHERE s.UserId = @UserId
    ORDER BY s.StarredAt DESC;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Msg_Search
    @UserId         UNIQUEIDENTIFIER,
    @Query          NVARCHAR(200),
    @ConversationId UNIQUEIDENTIFIER = NULL,
    @Limit          INT = 40
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Term NVARCHAR(202) = N'%' + LTRIM(RTRIM(@Query)) + N'%';

    SELECT TOP (@Limit) m.Id, m.ConversationId, m.SenderId, u.DisplayName AS SenderName, m.Type, m.Body, m.CreatedAt
    FROM dbo.Messages m
    INNER JOIN dbo.ConversationParticipants cp ON cp.ConversationId = m.ConversationId AND cp.UserId = @UserId AND cp.LeftAt IS NULL
    INNER JOIN dbo.Users u ON u.Id = m.SenderId
    WHERE m.IsDeletedForEveryone = 0
      AND (@ConversationId IS NULL OR m.ConversationId = @ConversationId)
      AND m.Body LIKE @Term
      AND NOT EXISTS (SELECT 1 FROM dbo.MessageHiddenForUsers h WHERE h.MessageId = m.Id AND h.UserId = @UserId)
    ORDER BY m.Id DESC;
END;
GO
