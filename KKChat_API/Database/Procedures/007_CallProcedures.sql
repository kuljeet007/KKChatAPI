-- ============================================================================
-- Phase 5 Stored Procedures: Audio/Video Calls, History & Call Links
-- ============================================================================

CREATE OR ALTER PROCEDURE dbo.usp_Call_Start
    @InitiatorId    UNIQUEIDENTIFIER,
    @ConversationId UNIQUEIDENTIFIER = NULL,
    @CallType       TINYINT,
    @IsGroup        BIT,
    @RoomId         NVARCHAR(100),
    @ParticipantIds dbo.udtt_GuidList READONLY
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @CallId UNIQUEIDENTIFIER = NEWID();
    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();

    BEGIN TRY
        BEGIN TRAN;

        INSERT INTO dbo.Calls (Id, ConversationId, InitiatorId, CallType, IsGroup, RoomId, Status, StartedAt)
        VALUES (@CallId, @ConversationId, @InitiatorId, @CallType, @IsGroup, @RoomId, 1, @Now);

        INSERT INTO dbo.CallParticipants (CallId, UserId, Status, JoinedAt)
        VALUES (@CallId, @InitiatorId, 3, @Now);

        INSERT INTO dbo.CallParticipants (CallId, UserId, Status)
        SELECT @CallId, p.ItemId, 1
        FROM @ParticipantIds p
        WHERE p.ItemId <> @InitiatorId;

        COMMIT;

        SELECT Id, ConversationId, InitiatorId, CallType, IsGroup, RoomId, JoinLinkCode, Status, StartedAt, AnsweredAt, EndedAt, DurationSeconds
        FROM dbo.Calls WHERE Id = @CallId;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Call_UpdateParticipantState
    @CallId UNIQUEIDENTIFIER,
    @UserId UNIQUEIDENTIFIER,
    @Status TINYINT
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();

    UPDATE dbo.CallParticipants
    SET
        Status   = @Status,
        JoinedAt = CASE WHEN @Status = 3 AND JoinedAt IS NULL THEN @Now ELSE JoinedAt END,
        LeftAt   = CASE WHEN @Status IN (4, 5, 6) THEN @Now ELSE LeftAt END
    WHERE CallId = @CallId AND UserId = @UserId;

    IF @Status = 3
    BEGIN
        UPDATE dbo.Calls
        SET Status = 2, AnsweredAt = COALESCE(AnsweredAt, @Now)
        WHERE Id = @CallId AND Status = 1;
    END;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Call_End
    @CallId UNIQUEIDENTIFIER,
    @Status TINYINT = 3
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();

    UPDATE dbo.Calls
    SET
        Status          = @Status,
        EndedAt         = @Now,
        DurationSeconds = CASE WHEN AnsweredAt IS NOT NULL THEN DATEDIFF(SECOND, AnsweredAt, @Now) ELSE 0 END
    WHERE Id = @CallId AND EndedAt IS NULL;

    SELECT Id, Status, StartedAt, AnsweredAt, EndedAt, DurationSeconds
    FROM dbo.Calls WHERE Id = @CallId;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Call_CreateLink
    @InitiatorId UNIQUEIDENTIFIER,
    @CallType    TINYINT = 2
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @CallId UNIQUEIDENTIFIER = NEWID();
    DECLARE @Code NVARCHAR(32) = LOWER(LEFT(REPLACE(CONVERT(NVARCHAR(36), NEWID()), N'-', N''), 14));
    DECLARE @RoomId NVARCHAR(100) = N'link_' + @Code;

    INSERT INTO dbo.Calls (Id, InitiatorId, CallType, IsGroup, RoomId, JoinLinkCode, Status)
    VALUES (@CallId, @InitiatorId, @CallType, 1, @RoomId, @Code, 1);

    INSERT INTO dbo.CallParticipants (CallId, UserId, Status, JoinedAt)
    VALUES (@CallId, @InitiatorId, 3, SYSUTCDATETIME());

    SELECT Id, RoomId, JoinLinkCode, CallType, StartedAt FROM dbo.Calls WHERE Id = @CallId;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Call_GetHistory
    @UserId UNIQUEIDENTIFIER,
    @Filter NVARCHAR(16) = N'all', -- all | missed
    @Limit  INT = 50
AS
BEGIN
    SET NOCOUNT ON;

    SELECT TOP (@Limit)
        c.Id, c.ConversationId, c.InitiatorId, c.CallType, c.IsGroup, c.Status,
        c.StartedAt, c.AnsweredAt, c.EndedAt, c.DurationSeconds,
        my.Status AS MyParticipantStatus,
        PeerName = CASE
            WHEN c.IsGroup = 1 THEN COALESCE(conv.Title, N'Group Call')
            ELSE COALESCE(peer.DisplayName, initU.DisplayName)
        END,
        PeerUserId = CASE WHEN c.IsGroup = 1 THEN NULL ELSE COALESCE(peer.Id, initU.Id) END,
        IsOutgoing = CAST(CASE WHEN c.InitiatorId = @UserId THEN 1 ELSE 0 END AS BIT)
    FROM dbo.CallParticipants my
    INNER JOIN dbo.Calls c ON c.Id = my.CallId
    INNER JOIN dbo.Users initU ON initU.Id = c.InitiatorId
    LEFT JOIN dbo.Conversations conv ON conv.Id = c.ConversationId
    OUTER APPLY (
        SELECT TOP (1) u.Id, u.DisplayName
        FROM dbo.CallParticipants p2
        INNER JOIN dbo.Users u ON u.Id = p2.UserId
        WHERE p2.CallId = c.Id AND p2.UserId <> @UserId AND c.IsGroup = 0
    ) peer
    WHERE my.UserId = @UserId
      AND (@Filter <> N'missed' OR (c.InitiatorId <> @UserId AND (c.Status = 4 OR my.Status = 5)))
    ORDER BY c.StartedAt DESC;
END;
GO
