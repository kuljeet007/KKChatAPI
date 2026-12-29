-- ============================================================================
-- Phase 6 Stored Procedures: Self-Hosted KKPush & Automated Cleanup Jobs
-- ============================================================================

CREATE OR ALTER PROCEDURE dbo.usp_Push_UpsertEndpoint
    @DeviceId     UNIQUEIDENTIFIER,
    @UserId       UNIQUEIDENTIFIER,
    @Engine       TINYINT,
    @EndpointUri  NVARCHAR(500) = NULL,
    @TopicOrToken NVARCHAR(300),
    @P256dhKey    NVARCHAR(200) = NULL,
    @AuthSecret   NVARCHAR(100) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();

    MERGE dbo.PushEndpoints AS target
    USING (SELECT @DeviceId AS DeviceId) AS src
    ON target.DeviceId = src.DeviceId
    WHEN MATCHED THEN UPDATE SET
        Engine = @Engine,
        EndpointUri = @EndpointUri,
        TopicOrToken = @TopicOrToken,
        P256dhKey = @P256dhKey,
        AuthSecret = @AuthSecret,
        UpdatedAt = @Now
    WHEN NOT MATCHED THEN INSERT
        (DeviceId, UserId, Engine, EndpointUri, TopicOrToken, P256dhKey, AuthSecret, UpdatedAt)
    VALUES
        (@DeviceId, @UserId, @Engine, @EndpointUri, @TopicOrToken, @P256dhKey, @AuthSecret, @Now);
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Push_DeleteEndpoint
    @DeviceId UNIQUEIDENTIFIER,
    @UserId   UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    DELETE FROM dbo.PushEndpoints WHERE DeviceId = @DeviceId AND UserId = @UserId;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Push_EnqueueWake
    @UserId       UNIQUEIDENTIFIER,
    @PayloadType  TINYINT,
    @EnvelopeJson NVARCHAR(1000),
    @Priority     TINYINT = 1,
    @TtlSeconds   INT = 86400
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Expires DATETIME2(3) = DATEADD(SECOND, @TtlSeconds, SYSUTCDATETIME());

    INSERT INTO dbo.OfflinePushQueue (DeviceId, UserId, PayloadType, EnvelopeJson, Priority, ExpiresAtUtc)
    SELECT pe.DeviceId, pe.UserId, @PayloadType, @EnvelopeJson, @Priority, @Expires
    FROM dbo.PushEndpoints pe
    INNER JOIN dbo.UserDevices d ON d.Id = pe.DeviceId AND d.IsRevoked = 0
    WHERE pe.UserId = @UserId;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Push_DequeuePendingBatch
    @BatchSize INT = 50
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @Claimed TABLE (Id BIGINT, DeviceId UNIQUEIDENTIFIER, UserId UNIQUEIDENTIFIER, PayloadType TINYINT, EnvelopeJson NVARCHAR(1000));

    ;WITH NextBatch AS (
        SELECT TOP (@BatchSize) *
        FROM dbo.OfflinePushQueue WITH (UPDLOCK, READPAST, ROWLOCK)
        WHERE DeliveredAtUtc IS NULL AND ExpiresAtUtc > @Now AND Attempts < 5
        ORDER BY Priority DESC, Id ASC
    )
    UPDATE NextBatch
    SET Attempts = Attempts + 1
    OUTPUT inserted.Id, inserted.DeviceId, inserted.UserId, inserted.PayloadType, inserted.EnvelopeJson INTO @Claimed;

    SELECT c.Id, c.DeviceId, c.UserId, c.PayloadType, c.EnvelopeJson,
           pe.Engine, pe.EndpointUri, pe.TopicOrToken
    FROM @Claimed c
    INNER JOIN dbo.PushEndpoints pe ON pe.DeviceId = c.DeviceId;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Push_MarkDelivered
    @Id BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.OfflinePushQueue SET DeliveredAtUtc = SYSUTCDATETIME() WHERE Id = @Id;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Cleanup_PurgeExpiredData
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();

    -- Soft-tombstone expired disappearing messages
    UPDATE dbo.Messages
    SET IsDeletedForEveryone = 1, Body = NULL, MetadataJson = NULL, SealedPayload = NULL, DeletedForEveryoneAt = @Now, UpdatedAt = @Now
    WHERE ExpiresAt IS NOT NULL AND ExpiresAt <= @Now AND IsDeletedForEveryone = 0;

    -- Purge old OTPs & expired/revoked refresh tokens
    DELETE FROM dbo.OtpVerifications WHERE ExpiresAt < DATEADD(DAY, -1, @Now);
    DELETE FROM dbo.RefreshTokens WHERE ExpiresAt < @Now OR (RevokedAt IS NOT NULL AND RevokedAt < DATEADD(DAY, -7, @Now));

    -- Purge delivered or expired push envelopes older than 24h
    DELETE FROM dbo.OfflinePushQueue WHERE ExpiresAtUtc < @Now OR (DeliveredAtUtc IS NOT NULL AND DeliveredAtUtc < DATEADD(DAY, -1, @Now));
END;
GO
