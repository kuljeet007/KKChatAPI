-- ============================================================================
-- Phase 4 Stored Procedures: Groups, Roles, Invite Links, Polls,
-- Scheduled Messages (READPAST), Chat Folders & Group Events/RSVPs
-- ============================================================================

CREATE OR ALTER PROCEDURE dbo.usp_Group_Create
    @CreatorId   UNIQUEIDENTIFIER,
    @Title       NVARCHAR(100),
    @Description NVARCHAR(500) = NULL,
    @MemberIds   dbo.udtt_GuidList READONLY
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @ConvId UNIQUEIDENTIFIER = NEWID();
    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @SysMsgId BIGINT;

    BEGIN TRY
        BEGIN TRAN;

        INSERT INTO dbo.Conversations (Id, Type, Title, Description, CreatedBy, InviteCode, CreatedAt, UpdatedAt)
        VALUES (@ConvId, 2, @Title, @Description, @CreatorId, LOWER(LEFT(REPLACE(CONVERT(NVARCHAR(36), NEWID()), N'-', N''), 16)), @Now, @Now);

        -- Creator is Owner (Role = 3)
        INSERT INTO dbo.ConversationParticipants (ConversationId, UserId, Role, JoinedAt)
        VALUES (@ConvId, @CreatorId, 3, @Now);

        -- Initial members (Role = 1)
        INSERT INTO dbo.ConversationParticipants (ConversationId, UserId, Role, JoinedAt)
        SELECT @ConvId, m.ItemId, 1, @Now
        FROM @MemberIds m
        WHERE m.ItemId <> @CreatorId
          AND EXISTS (SELECT 1 FROM dbo.Users u WHERE u.Id = m.ItemId AND u.IsDeleted = 0);

        -- System message
        INSERT INTO dbo.Messages (ClientMessageId, ConversationId, SenderId, Type, Body, CreatedAt, UpdatedAt)
        VALUES (NEWID(), @ConvId, @CreatorId, 13, N'Group "' + @Title + N'" was created', @Now, @Now);
        SET @SysMsgId = SCOPE_IDENTITY();

        UPDATE dbo.Conversations SET LastMessageId = @SysMsgId, LastMessageAt = @Now WHERE Id = @ConvId;

        COMMIT;

        EXEC dbo.usp_Conv_GetByIdForUser @UserId = @CreatorId, @ConversationId = @ConvId;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Group_GetMembers
    @UserId         UNIQUEIDENTIFIER,
    @ConversationId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM dbo.itvf_CanAccessConversation(@UserId, @ConversationId)) RETURN;

    SELECT
        cp.UserId, cp.Role, cp.JoinedAt,
        u.Username, u.DisplayName, u.About, u.AvatarThumbUrl, u.IsOnline, u.LastSeenAt
    FROM dbo.ConversationParticipants cp
    INNER JOIN dbo.Users u ON u.Id = cp.UserId AND u.IsDeleted = 0
    WHERE cp.ConversationId = @ConversationId AND cp.LeftAt IS NULL
    ORDER BY cp.Role DESC, u.DisplayName ASC;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Group_AddMembersBatch
    @ActorId        UNIQUEIDENTIFIER,
    @ConversationId UNIQUEIDENTIFIER,
    @MemberIds      dbo.udtt_GuidList READONLY
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Role TINYINT, @AdminOnly BIT;
    SELECT @Role = cp.Role, @AdminOnly = c.AddMemberAdminOnly
    FROM dbo.ConversationParticipants cp
    INNER JOIN dbo.Conversations c ON c.Id = cp.ConversationId
    WHERE cp.ConversationId = @ConversationId AND cp.UserId = @ActorId AND cp.LeftAt IS NULL AND c.Type = 2;

    IF @Role IS NULL OR (@AdminOnly = 1 AND @Role < 2)
    BEGIN
        SELECT CAST(0 AS BIT) AS Ok, 0 AS AddedCount;
        RETURN;
    END;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @Added INT = 0;

    MERGE dbo.ConversationParticipants AS target
    USING (
        SELECT m.ItemId AS UserId
        FROM @MemberIds m
        INNER JOIN dbo.Users u ON u.Id = m.ItemId AND u.IsDeleted = 0
    ) AS src
    ON target.ConversationId = @ConversationId AND target.UserId = src.UserId
    WHEN MATCHED AND target.LeftAt IS NOT NULL THEN
        UPDATE SET LeftAt = NULL, RemovedBy = NULL, Role = 1, JoinedAt = @Now
    WHEN NOT MATCHED THEN
        INSERT (ConversationId, UserId, Role, JoinedAt) VALUES (@ConversationId, src.UserId, 1, @Now);

    SET @Added = @@ROWCOUNT;
    SELECT CAST(1 AS BIT) AS Ok, @Added AS AddedCount;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Group_UpdateMemberRole
    @ActorId        UNIQUEIDENTIFIER,
    @ConversationId UNIQUEIDENTIFIER,
    @TargetUserId   UNIQUEIDENTIFIER,
    @NewRole        TINYINT -- 1=Member, 2=Admin
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @ActorRole TINYINT = (SELECT Role FROM dbo.itvf_CanAccessConversation(@ActorId, @ConversationId));
    IF @ActorRole IS NULL OR @ActorRole < 2 OR @NewRole NOT IN (1, 2)
    BEGIN
        SELECT CAST(0 AS BIT) AS Ok;
        RETURN;
    END;

    UPDATE dbo.ConversationParticipants
    SET Role = @NewRole
    WHERE ConversationId = @ConversationId AND UserId = @TargetUserId AND LeftAt IS NULL AND Role < 3;

    SELECT CAST(CASE WHEN @@ROWCOUNT > 0 THEN 1 ELSE 0 END AS BIT) AS Ok;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Group_RemoveOrLeave
    @ActorId        UNIQUEIDENTIFIER,
    @ConversationId UNIQUEIDENTIFIER,
    @TargetUserId   UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @ActorRole TINYINT = (SELECT Role FROM dbo.itvf_CanAccessConversation(@ActorId, @ConversationId));
    IF @ActorRole IS NULL OR (@ActorId <> @TargetUserId AND @ActorRole < 2)
    BEGIN
        SELECT CAST(0 AS BIT) AS Ok;
        RETURN;
    END;

    UPDATE dbo.ConversationParticipants
    SET LeftAt = SYSUTCDATETIME(), RemovedBy = CASE WHEN @ActorId <> @TargetUserId THEN @ActorId ELSE NULL END
    WHERE ConversationId = @ConversationId AND UserId = @TargetUserId AND LeftAt IS NULL;

    SELECT CAST(CASE WHEN @@ROWCOUNT > 0 THEN 1 ELSE 0 END AS BIT) AS Ok;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Group_UpdateInfo
    @ActorId              UNIQUEIDENTIFIER,
    @ConversationId       UNIQUEIDENTIFIER,
    @Title                NVARCHAR(100) = NULL,
    @Description          NVARCHAR(500) = NULL,
    @EditInfoAdminOnly    BIT = NULL,
    @SendMessageAdminOnly BIT = NULL,
    @AddMemberAdminOnly   BIT = NULL,
    @ApproveNewMembers    BIT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Role TINYINT, @AdminOnly BIT;
    SELECT @Role = cp.Role, @AdminOnly = c.EditInfoAdminOnly
    FROM dbo.ConversationParticipants cp
    INNER JOIN dbo.Conversations c ON c.Id = cp.ConversationId
    WHERE cp.ConversationId = @ConversationId AND cp.UserId = @ActorId AND cp.LeftAt IS NULL AND c.Type = 2;

    IF @Role IS NULL OR (@AdminOnly = 1 AND @Role < 2)
    BEGIN
        SELECT CAST(0 AS BIT) AS Ok;
        RETURN;
    END;

    UPDATE dbo.Conversations
    SET
        Title                = COALESCE(@Title, Title),
        Description          = COALESCE(@Description, Description),
        EditInfoAdminOnly    = CASE WHEN @Role >= 2 THEN COALESCE(@EditInfoAdminOnly, EditInfoAdminOnly) ELSE EditInfoAdminOnly END,
        SendMessageAdminOnly = CASE WHEN @Role >= 2 THEN COALESCE(@SendMessageAdminOnly, SendMessageAdminOnly) ELSE SendMessageAdminOnly END,
        AddMemberAdminOnly   = CASE WHEN @Role >= 2 THEN COALESCE(@AddMemberAdminOnly, AddMemberAdminOnly) ELSE AddMemberAdminOnly END,
        ApproveNewMembers    = CASE WHEN @Role >= 2 THEN COALESCE(@ApproveNewMembers, ApproveNewMembers) ELSE ApproveNewMembers END,
        UpdatedAt            = SYSUTCDATETIME()
    WHERE Id = @ConversationId;

    SELECT CAST(1 AS BIT) AS Ok;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Group_ResetInviteLink
    @ActorId        UNIQUEIDENTIFIER,
    @ConversationId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Role TINYINT = (SELECT Role FROM dbo.itvf_CanAccessConversation(@ActorId, @ConversationId));
    IF @Role IS NULL OR @Role < 2
    BEGIN
        SELECT CAST(NULL AS NVARCHAR(32)) AS InviteCode;
        RETURN;
    END;

    DECLARE @Code NVARCHAR(32) = LOWER(LEFT(REPLACE(CONVERT(NVARCHAR(36), NEWID()), N'-', N''), 16));
    UPDATE dbo.Conversations SET InviteCode = @Code, UpdatedAt = SYSUTCDATETIME() WHERE Id = @ConversationId AND Type = 2;
    SELECT @Code AS InviteCode;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Group_JoinByInvite
    @UserId     UNIQUEIDENTIFIER,
    @InviteCode NVARCHAR(32)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @ConvId UNIQUEIDENTIFIER, @Approve BIT;
    SELECT @ConvId = Id, @Approve = ApproveNewMembers
    FROM dbo.Conversations WHERE InviteCode = @InviteCode AND Type = 2 AND IsDeleted = 0;

    IF @ConvId IS NULL
    BEGIN
        SELECT N'NOT_FOUND' AS Status, CAST(NULL AS UNIQUEIDENTIFIER) AS ConversationId;
        RETURN;
    END;

    IF @Approve = 1
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM dbo.GroupJoinRequests WHERE ConversationId = @ConvId AND UserId = @UserId AND Status = 1)
            INSERT INTO dbo.GroupJoinRequests (ConversationId, UserId, RequestedViaInvite, Status) VALUES (@ConvId, @UserId, 1, 1);

        SELECT N'PENDING_APPROVAL' AS Status, @ConvId AS ConversationId;
        RETURN;
    END;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    IF EXISTS (SELECT 1 FROM dbo.ConversationParticipants WHERE ConversationId = @ConvId AND UserId = @UserId)
        UPDATE dbo.ConversationParticipants SET LeftAt = NULL, RemovedBy = NULL, JoinedAt = @Now WHERE ConversationId = @ConvId AND UserId = @UserId;
    ELSE
        INSERT INTO dbo.ConversationParticipants (ConversationId, UserId, Role, JoinedAt) VALUES (@ConvId, @UserId, 1, @Now);

    SELECT N'JOINED' AS Status, @ConvId AS ConversationId;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Poll_Create
    @ConversationId UNIQUEIDENTIFIER,
    @SenderId       UNIQUEIDENTIFIER,
    @Question       NVARCHAR(300),
    @AllowMultiple  BIT,
    @OptionsJson    NVARCHAR(MAX) -- JSON array of strings ["Yes","No"]
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF NOT EXISTS (SELECT 1 FROM dbo.itvf_CanAccessConversation(@SenderId, @ConversationId))
    BEGIN
        THROW 50403, 'FORBIDDEN_CONVERSATION', 1;
    END;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @MsgId BIGINT;

    BEGIN TRY
        BEGIN TRAN;

        INSERT INTO dbo.Messages (ClientMessageId, ConversationId, SenderId, Type, Body, CreatedAt, UpdatedAt)
        VALUES (NEWID(), @ConversationId, @SenderId, 11, @Question, @Now, @Now);
        SET @MsgId = SCOPE_IDENTITY();

        INSERT INTO dbo.Polls (MessageId, Question, AllowMultiple, CreatedAt)
        VALUES (@MsgId, @Question, @AllowMultiple, @Now);

        INSERT INTO dbo.PollOptions (PollMessageId, Label, SortOrder)
        SELECT @MsgId, [value], CAST([key] AS INT)
        FROM OPENJSON(@OptionsJson);

        UPDATE dbo.Conversations SET LastMessageId = @MsgId, LastMessageAt = @Now, UpdatedAt = @Now WHERE Id = @ConversationId;

        COMMIT;
        EXEC dbo.usp_Poll_GetResults @UserId = @SenderId, @PollMessageId = @MsgId;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Poll_GetResults
    @UserId        UNIQUEIDENTIFIER,
    @PollMessageId BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT
        p.MessageId, p.Question, p.AllowMultiple, p.IsClosed,
        o.Id AS OptionId, o.Label, o.SortOrder,
        VoteCount = (SELECT COUNT(*) FROM dbo.PollVotes v WHERE v.PollOptionId = o.Id),
        MyVote = CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.PollVotes v WHERE v.PollOptionId = o.Id AND v.UserId = @UserId) THEN 1 ELSE 0 END AS BIT)
    FROM dbo.Polls p
    INNER JOIN dbo.PollOptions o ON o.PollMessageId = p.MessageId
    WHERE p.MessageId = @PollMessageId
    ORDER BY o.SortOrder ASC;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Poll_CastVote
    @UserId        UNIQUEIDENTIFIER,
    @PollMessageId BIGINT,
    @OptionId      BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @AllowMulti BIT = (SELECT AllowMultiple FROM dbo.Polls WHERE MessageId = @PollMessageId AND IsClosed = 0);
    IF @AllowMulti IS NULL RETURN;

    IF @AllowMulti = 0
    BEGIN
        DELETE v FROM dbo.PollVotes v
        INNER JOIN dbo.PollOptions o ON o.Id = v.PollOptionId
        WHERE o.PollMessageId = @PollMessageId AND v.UserId = @UserId AND v.PollOptionId <> @OptionId;
    END;

    IF EXISTS (SELECT 1 FROM dbo.PollVotes WHERE PollOptionId = @OptionId AND UserId = @UserId)
        DELETE FROM dbo.PollVotes WHERE PollOptionId = @OptionId AND UserId = @UserId;
    ELSE
        INSERT INTO dbo.PollVotes (PollOptionId, UserId) VALUES (@OptionId, @UserId);

    EXEC dbo.usp_Poll_GetResults @UserId = @UserId, @PollMessageId = @PollMessageId;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Scheduled_Enqueue
    @ConversationId  UNIQUEIDENTIFIER,
    @SenderId        UNIQUEIDENTIFIER,
    @Body            NVARCHAR(MAX),
    @IsSilent        BIT = 0,
    @ScheduledForUtc DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM dbo.itvf_CanAccessConversation(@SenderId, @ConversationId))
        THROW 50403, 'FORBIDDEN_CONVERSATION', 1;

    INSERT INTO dbo.ScheduledMessages (ConversationId, SenderId, Type, Body, IsSilent, ScheduledForUtc)
    VALUES (@ConversationId, @SenderId, 1, @Body, @IsSilent, @ScheduledForUtc);

    SELECT Id, ConversationId, SenderId, Body, IsSilent, ScheduledForUtc, Status, CreatedAt
    FROM dbo.ScheduledMessages WHERE Id = SCOPE_IDENTITY();
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Scheduled_ClaimDueBatch
    @BatchSize INT = 25
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    ;WITH Due AS (
        SELECT TOP (@BatchSize) *
        FROM dbo.ScheduledMessages WITH (UPDLOCK, READPAST, ROWLOCK)
        WHERE Status = 0 AND ScheduledForUtc <= SYSUTCDATETIME()
        ORDER BY ScheduledForUtc ASC
    )
    UPDATE Due
    SET Status = 1
    OUTPUT inserted.Id, inserted.ConversationId, inserted.SenderId, inserted.Type, inserted.Body, inserted.IsSilent;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Scheduled_GetMine
    @UserId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Id, ConversationId, SenderId, Body, IsSilent, ScheduledForUtc, Status, CreatedAt
    FROM dbo.ScheduledMessages
    WHERE SenderId = @UserId AND Status = 0
    ORDER BY ScheduledForUtc ASC;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Scheduled_Cancel
    @UserId UNIQUEIDENTIFIER,
    @Id     BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.ScheduledMessages SET Status = 2 WHERE Id = @Id AND SenderId = @UserId AND Status = 0;
    SELECT @@ROWCOUNT AS Affected;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Folder_UpsertWithMembers
    @UserId          UNIQUEIDENTIFIER,
    @FolderId        UNIQUEIDENTIFIER = NULL,
    @Name            NVARCHAR(40),
    @Icon            NVARCHAR(32) = NULL,
    @ColorHex        CHAR(7) = NULL,
    @ConversationIds dbo.udtt_GuidList READONLY
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @ActualId UNIQUEIDENTIFIER = ISNULL(@FolderId, NEWID());

    BEGIN TRY
        BEGIN TRAN;
        IF EXISTS (SELECT 1 FROM dbo.ChatFolders WHERE Id = @ActualId AND UserId = @UserId)
            UPDATE dbo.ChatFolders SET Name = @Name, Icon = @Icon, ColorHex = @ColorHex WHERE Id = @ActualId;
        ELSE
            INSERT INTO dbo.ChatFolders (Id, UserId, Name, Icon, ColorHex) VALUES (@ActualId, @UserId, @Name, @Icon, @ColorHex);

        DELETE FROM dbo.ChatFolderMembers WHERE FolderId = @ActualId;
        INSERT INTO dbo.ChatFolderMembers (FolderId, ConversationId)
        SELECT @ActualId, ItemId FROM @ConversationIds;
        COMMIT;

        SELECT Id, Name, Icon, ColorHex, SortOrder FROM dbo.ChatFolders WHERE Id = @ActualId;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Folder_GetForUser
    @UserId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SELECT f.Id, f.Name, f.Icon, f.ColorHex, f.SortOrder, m.ConversationId
    FROM dbo.ChatFolders f
    LEFT JOIN dbo.ChatFolderMembers m ON m.FolderId = f.Id
    WHERE f.UserId = @UserId
    ORDER BY f.SortOrder ASC, f.CreatedAt ASC;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Event_RsvpUpsert
    @UserId         UNIQUEIDENTIFIER,
    @EventMessageId BIGINT,
    @Status         TINYINT
AS
BEGIN
    SET NOCOUNT ON;
    MERGE dbo.GroupEventRsvps AS target
    USING (SELECT @EventMessageId AS EventMessageId, @UserId AS UserId) AS src
    ON target.EventMessageId = src.EventMessageId AND target.UserId = src.UserId
    WHEN MATCHED THEN UPDATE SET Status = @Status, UpdatedAt = SYSUTCDATETIME()
    WHEN NOT MATCHED THEN INSERT (EventMessageId, UserId, Status) VALUES (src.EventMessageId, src.UserId, @Status);
END;
GO
