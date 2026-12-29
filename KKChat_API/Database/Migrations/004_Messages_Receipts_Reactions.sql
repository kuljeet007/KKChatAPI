-- ============================================================================
-- Migration 004: Messages, Hidden/Deleted, Attachments, Receipts, Reactions, Stars & Pins
-- Target: SQL Server (KKChat_DB)
-- ============================================================================

IF OBJECT_ID('dbo.Messages', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Messages
    (
        Id                     BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Messages PRIMARY KEY,
        ClientMessageId        UNIQUEIDENTIFIER     NOT NULL,
        ConversationId         UNIQUEIDENTIFIER     NOT NULL CONSTRAINT FK_Msg_Conv REFERENCES dbo.Conversations(Id),
        SenderId               UNIQUEIDENTIFIER     NOT NULL CONSTRAINT FK_Msg_Sender REFERENCES dbo.Users(Id),
        Type                   TINYINT              NOT NULL CONSTRAINT DF_Msg_Type DEFAULT (1), -- 1=Text,2=Image,3=Video,4=Voice,5=Audio,6=Doc,7=Location,8=Contact,9=Sticker,10=GIF,11=Poll,12=CallLog,13=System,14=Event
        Body                   NVARCHAR(MAX)        NULL,
        MetadataJson           NVARCHAR(MAX)        NULL,
        ReplyToMessageId       BIGINT               NULL CONSTRAINT FK_Msg_Reply REFERENCES dbo.Messages(Id),
        ForwardedFromMessageId BIGINT               NULL,
        ForwardCount           INT                  NOT NULL CONSTRAINT DF_Msg_FwdCount DEFAULT (0),
        IsViewOnce             BIT                  NOT NULL CONSTRAINT DF_Msg_ViewOnce DEFAULT (0),
        IsSilent               BIT                  NOT NULL CONSTRAINT DF_Msg_Silent DEFAULT (0),
        IsEncrypted            BIT                  NOT NULL CONSTRAINT DF_Msg_Encrypted DEFAULT (0),
        EnvelopeType           TINYINT              NOT NULL CONSTRAINT DF_Msg_EnvType DEFAULT (0),
        SealedPayload          VARBINARY(MAX)       NULL,
        IsEdited               BIT                  NOT NULL CONSTRAINT DF_Msg_Edited DEFAULT (0),
        EditedAt               DATETIME2(3)         NULL,
        IsDeletedForEveryone   BIT                  NOT NULL CONSTRAINT DF_Msg_DelAll DEFAULT (0),
        DeletedForEveryoneAt   DATETIME2(3)         NULL,
        ExpiresAt              DATETIME2(3)         NULL,
        MentionedUserIdsJson   NVARCHAR(MAX)        NULL,
        CreatedAt              DATETIME2(3)         NOT NULL CONSTRAINT DF_Msg_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt              DATETIME2(3)         NOT NULL CONSTRAINT DF_Msg_UpdatedAt DEFAULT SYSUTCDATETIME()
    );

    CREATE UNIQUE INDEX UX_Messages_SenderClient ON dbo.Messages (SenderId, ClientMessageId);
    CREATE INDEX IX_Messages_ConvCursor ON dbo.Messages (ConversationId, Id DESC)
        INCLUDE (SenderId, Type, IsDeletedForEveryone, CreatedAt, ExpiresAt);
    CREATE INDEX IX_Messages_ExpiresAt ON dbo.Messages (ExpiresAt) WHERE ExpiresAt IS NOT NULL;
    CREATE INDEX IX_Messages_UpdatedSync ON dbo.Messages (ConversationId, UpdatedAt);
END;
GO

IF OBJECT_ID('dbo.MessageHiddenForUsers', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.MessageHiddenForUsers
    (
        MessageId BIGINT           NOT NULL CONSTRAINT FK_MHFU_Msg REFERENCES dbo.Messages(Id),
        UserId    UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_MHFU_User REFERENCES dbo.Users(Id),
        HiddenAt  DATETIME2(3)     NOT NULL CONSTRAINT DF_MHFU_At DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_MessageHiddenForUsers PRIMARY KEY (MessageId, UserId)
    );
END;
GO

IF OBJECT_ID('dbo.MessageAttachments', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.MessageAttachments
    (
        Id                  UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_MessageAttachments PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
        MessageId           BIGINT           NOT NULL CONSTRAINT FK_MA_Msg REFERENCES dbo.Messages(Id),
        StorageKey          NVARCHAR(500)    NOT NULL,
        Url                 NVARCHAR(500)    NOT NULL,
        ThumbnailUrl        NVARCHAR(500)    NULL,
        MimeType            NVARCHAR(100)    NOT NULL,
        FileName            NVARCHAR(255)    NULL,
        FileSizeBytes       BIGINT           NOT NULL,
        Width               INT              NULL,
        Height              INT              NULL,
        DurationMs          INT              NULL,
        BlurHash            NVARCHAR(100)    NULL,
        WaveformJson        NVARCHAR(MAX)    NULL,
        ContentHashSha256   CHAR(64)         NULL,
        IsHd                BIT              NOT NULL CONSTRAINT DF_MA_IsHd DEFAULT (0),
        IsEncrypted         BIT              NOT NULL CONSTRAINT DF_MA_IsEnc DEFAULT (0),
        ViewedByRecipientAt DATETIME2(3)     NULL,
        SortOrder           INT              NOT NULL CONSTRAINT DF_MA_Sort DEFAULT (0)
    );

    CREATE INDEX IX_MA_MessageId ON dbo.MessageAttachments (MessageId, SortOrder);
END;
GO

IF OBJECT_ID('dbo.MessageReceipts', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.MessageReceipts
    (
        MessageId   BIGINT           NOT NULL CONSTRAINT FK_MR_Msg REFERENCES dbo.Messages(Id),
        UserId      UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_MR_User REFERENCES dbo.Users(Id),
        DeliveredAt DATETIME2(3)     NULL,
        ReadAt      DATETIME2(3)     NULL,
        PlayedAt    DATETIME2(3)     NULL,
        CONSTRAINT PK_MessageReceipts PRIMARY KEY (MessageId, UserId)
    );

    CREATE INDEX IX_MR_UserRead ON dbo.MessageReceipts (UserId, MessageId);
END;
GO

IF OBJECT_ID('dbo.MessageReactions', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.MessageReactions
    (
        MessageId BIGINT           NOT NULL CONSTRAINT FK_React_Msg REFERENCES dbo.Messages(Id),
        UserId    UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_React_User REFERENCES dbo.Users(Id),
        Emoji     NVARCHAR(16)     NOT NULL,
        CreatedAt DATETIME2(3)     NOT NULL CONSTRAINT DF_React_At DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_MessageReactions PRIMARY KEY (MessageId, UserId)
    );
END;
GO

IF OBJECT_ID('dbo.StarredMessages', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.StarredMessages
    (
        UserId         UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Star_User REFERENCES dbo.Users(Id),
        MessageId      BIGINT           NOT NULL CONSTRAINT FK_Star_Msg REFERENCES dbo.Messages(Id),
        ConversationId UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Star_Conv REFERENCES dbo.Conversations(Id),
        StarredAt      DATETIME2(3)     NOT NULL CONSTRAINT DF_Star_At DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_StarredMessages PRIMARY KEY (UserId, MessageId)
    );

    CREATE INDEX IX_Star_UserTime ON dbo.StarredMessages (UserId, StarredAt DESC);
END;
GO

IF OBJECT_ID('dbo.PinnedMessages', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PinnedMessages
    (
        Id             BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_PinnedMessages PRIMARY KEY,
        ConversationId UNIQUEIDENTIFIER     NOT NULL CONSTRAINT FK_Pin_Conv REFERENCES dbo.Conversations(Id),
        MessageId      BIGINT               NOT NULL CONSTRAINT FK_Pin_Msg REFERENCES dbo.Messages(Id),
        PinnedBy       UNIQUEIDENTIFIER     NOT NULL CONSTRAINT FK_Pin_User REFERENCES dbo.Users(Id),
        ExpiresAt      DATETIME2(3)         NULL,
        PinnedAt       DATETIME2(3)         NOT NULL CONSTRAINT DF_Pin_At DEFAULT SYSUTCDATETIME()
    );

    CREATE UNIQUE INDEX UX_PinnedMessages_ConvMsg ON dbo.PinnedMessages (ConversationId, MessageId);
END;
GO
