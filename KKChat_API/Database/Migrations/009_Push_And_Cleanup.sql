-- ============================================================================
-- Migration 009: 100% FCM-Free Self-Hosted KKPush Endpoints & Offline Queue
-- Target: SQL Server (KKChat_DB)
-- ============================================================================

IF OBJECT_ID('dbo.PushEndpoints', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PushEndpoints
    (
        DeviceId        UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_PushEndpoints PRIMARY KEY
                                         CONSTRAINT FK_PE_Device REFERENCES dbo.UserDevices(Id),
        UserId          UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_PE_User REFERENCES dbo.Users(Id),
        Engine          TINYINT          NOT NULL CONSTRAINT CK_PE_Engine CHECK (Engine IN (1, 2, 3, 4)), -- 1=MqttKKPush, 2=UnifiedPushNtfy, 3=AppleApns, 4=WebPush
        EndpointUri     NVARCHAR(500)    NULL,
        TopicOrToken    NVARCHAR(300)    NOT NULL,
        P256dhKey       NVARCHAR(200)    NULL,
        AuthSecret      NVARCHAR(100)    NULL,
        LastConnectedAt DATETIME2(3)     NULL,
        UpdatedAt       DATETIME2(3)     NOT NULL CONSTRAINT DF_PE_UpdatedAt DEFAULT SYSUTCDATETIME()
    );

    CREATE INDEX IX_PE_UserId ON dbo.PushEndpoints (UserId);
END;
GO

IF OBJECT_ID('dbo.OfflinePushQueue', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.OfflinePushQueue
    (
        Id             BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_OfflinePushQueue PRIMARY KEY,
        DeviceId       UNIQUEIDENTIFIER     NOT NULL CONSTRAINT FK_OPQ_Device REFERENCES dbo.UserDevices(Id),
        UserId         UNIQUEIDENTIFIER     NOT NULL CONSTRAINT FK_OPQ_User REFERENCES dbo.Users(Id),
        PayloadType    TINYINT              NOT NULL, -- 1=MessageWake, 2=CallRing, 3=CallCancel, 4=SyncHint
        EnvelopeJson   NVARCHAR(1000)       NOT NULL, -- Wake hint ONLY — zero plaintext!
        Priority       TINYINT              NOT NULL CONSTRAINT DF_OPQ_Priority DEFAULT (1),
        Attempts       INT                  NOT NULL CONSTRAINT DF_OPQ_Attempts DEFAULT (0),
        ExpiresAtUtc   DATETIME2(3)         NOT NULL,
        DeliveredAtUtc DATETIME2(3)         NULL,
        CreatedAt      DATETIME2(3)         NOT NULL CONSTRAINT DF_OPQ_CreatedAt DEFAULT SYSUTCDATETIME()
    );

    CREATE INDEX IX_OPQ_Pending ON dbo.OfflinePushQueue (Priority DESC, Id ASC) WHERE DeliveredAtUtc IS NULL;
END;
GO
