-- ============================================================================
-- Migration 008: Voice & Video Calls and Call Participants
-- Target: SQL Server (KKChat_DB)
-- ============================================================================

IF OBJECT_ID('dbo.Calls', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Calls
    (
        Id              UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Calls PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
        ConversationId  UNIQUEIDENTIFIER NULL     CONSTRAINT FK_Calls_Conv REFERENCES dbo.Conversations(Id),
        InitiatorId     UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Calls_Init REFERENCES dbo.Users(Id),
        CallType        TINYINT          NOT NULL CONSTRAINT CK_Calls_Type CHECK (CallType IN (1, 2)), -- 1=Audio, 2=Video
        IsGroup         BIT              NOT NULL CONSTRAINT DF_Calls_Group DEFAULT (0),
        RoomId          NVARCHAR(100)    NOT NULL,
        JoinLinkCode    NVARCHAR(32)     NULL,
        Status          TINYINT          NOT NULL CONSTRAINT DF_Calls_Status DEFAULT (1), -- 1=Ringing,2=Ongoing,3=Ended,4=Missed,5=Declined,6=Busy,7=Failed
        StartedAt       DATETIME2(3)     NOT NULL CONSTRAINT DF_Calls_Started DEFAULT SYSUTCDATETIME(),
        AnsweredAt      DATETIME2(3)     NULL,
        EndedAt         DATETIME2(3)     NULL,
        DurationSeconds INT              NULL
    );

    CREATE UNIQUE INDEX UX_Calls_JoinLink ON dbo.Calls (JoinLinkCode) WHERE JoinLinkCode IS NOT NULL;
    CREATE INDEX IX_Calls_Started ON dbo.Calls (StartedAt DESC);
END;
GO

IF OBJECT_ID('dbo.CallParticipants', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.CallParticipants
    (
        CallId   UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_CallP_Call REFERENCES dbo.Calls(Id),
        UserId   UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_CallP_User REFERENCES dbo.Users(Id),
        Status   TINYINT          NOT NULL CONSTRAINT DF_CallP_Status DEFAULT (1), -- 1=Invited,2=Ringing,3=Joined,4=Declined,5=Missed,6=Left
        JoinedAt DATETIME2(3)     NULL,
        LeftAt   DATETIME2(3)     NULL,
        CONSTRAINT PK_CallParticipants PRIMARY KEY (CallId, UserId)
    );

    CREATE INDEX IX_CallP_User ON dbo.CallParticipants (UserId, CallId);
END;
GO
