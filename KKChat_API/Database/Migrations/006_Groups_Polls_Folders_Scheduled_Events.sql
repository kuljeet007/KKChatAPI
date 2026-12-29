-- ============================================================================
-- Migration 006: Polls, Scheduled Messages, Chat Folders & Group Events/RSVPs
-- Target: SQL Server (KKChat_DB)
-- ============================================================================

IF OBJECT_ID('dbo.Polls', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Polls
    (
        MessageId     BIGINT        NOT NULL CONSTRAINT PK_Polls PRIMARY KEY CONSTRAINT FK_Polls_Msg REFERENCES dbo.Messages(Id),
        Question      NVARCHAR(300) NOT NULL,
        AllowMultiple BIT           NOT NULL CONSTRAINT DF_Polls_Multi DEFAULT (0),
        IsClosed      BIT           NOT NULL CONSTRAINT DF_Polls_Closed DEFAULT (0),
        CreatedAt     DATETIME2(3)  NOT NULL CONSTRAINT DF_Polls_CreatedAt DEFAULT SYSUTCDATETIME()
    );
END;
GO

IF OBJECT_ID('dbo.PollOptions', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PollOptions
    (
        Id            BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_PollOptions PRIMARY KEY,
        PollMessageId BIGINT               NOT NULL CONSTRAINT FK_PollOpt_Poll REFERENCES dbo.Polls(MessageId),
        Label         NVARCHAR(150)        NOT NULL,
        SortOrder     INT                  NOT NULL CONSTRAINT DF_PollOpt_Sort DEFAULT (0)
    );

    CREATE INDEX IX_PollOptions_Poll ON dbo.PollOptions (PollMessageId, SortOrder);
END;
GO

IF OBJECT_ID('dbo.PollVotes', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PollVotes
    (
        PollOptionId BIGINT           NOT NULL CONSTRAINT FK_PollVote_Opt REFERENCES dbo.PollOptions(Id),
        UserId       UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_PollVote_User REFERENCES dbo.Users(Id),
        VotedAt      DATETIME2(3)     NOT NULL CONSTRAINT DF_PollVote_At DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_PollVotes PRIMARY KEY (PollOptionId, UserId)
    );
END;
GO

IF OBJECT_ID('dbo.ScheduledMessages', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ScheduledMessages
    (
        Id              BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ScheduledMessages PRIMARY KEY,
        ConversationId  UNIQUEIDENTIFIER     NOT NULL CONSTRAINT FK_Sched_Conv REFERENCES dbo.Conversations(Id),
        SenderId        UNIQUEIDENTIFIER     NOT NULL CONSTRAINT FK_Sched_User REFERENCES dbo.Users(Id),
        Type            TINYINT              NOT NULL CONSTRAINT DF_Sched_Type DEFAULT (1),
        Body            NVARCHAR(MAX)        NULL,
        MetadataJson    NVARCHAR(MAX)        NULL,
        IsSilent        BIT                  NOT NULL CONSTRAINT DF_Sched_Silent DEFAULT (0),
        ScheduledForUtc DATETIME2(3)         NOT NULL,
        Status          TINYINT              NOT NULL CONSTRAINT DF_Sched_Status DEFAULT (0), -- 0=Pending,1=Sent,2=Cancelled,3=Failed
        SentMessageId   BIGINT               NULL,
        CreatedAt       DATETIME2(3)         NOT NULL CONSTRAINT DF_Sched_At DEFAULT SYSUTCDATETIME()
    );

    CREATE INDEX IX_Scheduled_Due ON dbo.ScheduledMessages (ScheduledForUtc) WHERE Status = 0;
END;
GO

IF OBJECT_ID('dbo.ChatFolders', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ChatFolders
    (
        Id        UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_ChatFolders PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
        UserId    UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Folder_User REFERENCES dbo.Users(Id),
        Name      NVARCHAR(40)     NOT NULL,
        Icon      NVARCHAR(32)     NULL,
        ColorHex  CHAR(7)          NULL,
        SortOrder INT              NOT NULL CONSTRAINT DF_Folder_Sort DEFAULT (0),
        CreatedAt DATETIME2(3)     NOT NULL CONSTRAINT DF_Folder_At DEFAULT SYSUTCDATETIME()
    );

    CREATE INDEX IX_ChatFolders_User ON dbo.ChatFolders (UserId, SortOrder);
END;
GO

IF OBJECT_ID('dbo.ChatFolderMembers', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ChatFolderMembers
    (
        FolderId       UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_FM_Folder REFERENCES dbo.ChatFolders(Id),
        ConversationId UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_FM_Conv REFERENCES dbo.Conversations(Id),
        CONSTRAINT PK_ChatFolderMembers PRIMARY KEY (FolderId, ConversationId)
    );
END;
GO

IF OBJECT_ID('dbo.GroupEvents', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.GroupEvents
    (
        MessageId    BIGINT        NOT NULL CONSTRAINT PK_GroupEvents PRIMARY KEY CONSTRAINT FK_GE_Msg REFERENCES dbo.Messages(Id),
        Title        NVARCHAR(150) NOT NULL,
        Description  NVARCHAR(500) NULL,
        StartsAtUtc  DATETIME2(3)  NOT NULL,
        EndsAtUtc    DATETIME2(3)  NULL,
        LocationName NVARCHAR(200) NULL,
        IsCancelled  BIT           NOT NULL CONSTRAINT DF_GE_Cancel DEFAULT (0)
    );
END;
GO

IF OBJECT_ID('dbo.GroupEventRsvps', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.GroupEventRsvps
    (
        EventMessageId BIGINT           NOT NULL CONSTRAINT FK_GER_Event REFERENCES dbo.GroupEvents(MessageId),
        UserId         UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_GER_User REFERENCES dbo.Users(Id),
        Status         TINYINT          NOT NULL CONSTRAINT CK_GER_Status CHECK (Status IN (1, 2, 3)), -- 1=Going,2=Maybe,3=Declined
        UpdatedAt      DATETIME2(3)     NOT NULL CONSTRAINT DF_GER_At DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_GroupEventRsvps PRIMARY KEY (EventMessageId, UserId)
    );
END;
GO
