-- ============================================================================
-- Migration 003: Conversations, Participants & Group Join Requests
-- Target: SQL Server (KKChat_DB)
-- ============================================================================

IF OBJECT_ID('dbo.Conversations', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Conversations
    (
        Id                   UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Conversations PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
        Type                 TINYINT          NOT NULL CONSTRAINT CK_Conv_Type CHECK (Type IN (1, 2, 3)), -- 1=Direct, 2=Group, 3=Self
        DirectKey            NVARCHAR(80)     NULL,
        Title                NVARCHAR(100)    NULL,
        Description          NVARCHAR(500)    NULL,
        AvatarUrl            NVARCHAR(500)    NULL,
        CreatedBy            UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Conv_Creator REFERENCES dbo.Users(Id),
        LastMessageId        BIGINT           NULL,
        LastMessageAt        DATETIME2(3)     NULL,
        DisappearingSeconds  INT              NULL,
        EditInfoAdminOnly    BIT              NOT NULL CONSTRAINT DF_Conv_EditInfo DEFAULT (0),
        SendMessageAdminOnly BIT              NOT NULL CONSTRAINT DF_Conv_SendMsg DEFAULT (0),
        AddMemberAdminOnly   BIT              NOT NULL CONSTRAINT DF_Conv_AddMem DEFAULT (0),
        ApproveNewMembers    BIT              NOT NULL CONSTRAINT DF_Conv_ApproveMem DEFAULT (0),
        InviteCode           NVARCHAR(32)     NULL,
        InviteCodeExpiresAt  DATETIME2(3)     NULL,
        IsDeleted            BIT              NOT NULL CONSTRAINT DF_Conv_IsDeleted DEFAULT (0),
        CreatedAt            DATETIME2(3)     NOT NULL CONSTRAINT DF_Conv_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt            DATETIME2(3)     NOT NULL CONSTRAINT DF_Conv_UpdatedAt DEFAULT SYSUTCDATETIME()
    );

    CREATE UNIQUE INDEX UX_Conversations_DirectKey ON dbo.Conversations (DirectKey) WHERE DirectKey IS NOT NULL;
    CREATE UNIQUE INDEX UX_Conversations_InviteCode ON dbo.Conversations (InviteCode) WHERE InviteCode IS NOT NULL;
    CREATE INDEX IX_Conversations_LastMsgAt ON dbo.Conversations (LastMessageAt DESC) WHERE IsDeleted = 0;
END;
GO

IF OBJECT_ID('dbo.ConversationParticipants', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ConversationParticipants
    (
        ConversationId         UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_CP_Conv REFERENCES dbo.Conversations(Id),
        UserId                 UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_CP_User REFERENCES dbo.Users(Id),
        Role                   TINYINT          NOT NULL CONSTRAINT DF_CP_Role DEFAULT (1) CONSTRAINT CK_CP_Role CHECK (Role IN (1, 2, 3)), -- 1=Member, 2=Admin, 3=Owner
        JoinedAt               DATETIME2(3)     NOT NULL CONSTRAINT DF_CP_JoinedAt DEFAULT SYSUTCDATETIME(),
        LeftAt                 DATETIME2(3)     NULL,
        RemovedBy              UNIQUEIDENTIFIER NULL,
        IsPinned               BIT              NOT NULL CONSTRAINT DF_CP_Pinned DEFAULT (0),
        PinOrder               INT              NULL,
        IsArchived             BIT              NOT NULL CONSTRAINT DF_CP_Archived DEFAULT (0),
        IsLocked               BIT              NOT NULL CONSTRAINT DF_CP_Locked DEFAULT (0),
        IsFavorite             BIT              NOT NULL CONSTRAINT DF_CP_Fav DEFAULT (0),
        MutedUntil             DATETIME2(3)     NULL,
        CustomTone             NVARCHAR(100)    NULL,
        WallpaperOverride      NVARCHAR(300)    NULL,
        ThemeAccentOverride    NVARCHAR(32)     NULL,
        LastReadMessageId      BIGINT           NULL,
        LastDeliveredMessageId BIGINT           NULL,
        ClearedBeforeMessageId BIGINT           NULL,
        UnreadCount            INT              NOT NULL CONSTRAINT DF_CP_Unread DEFAULT (0),
        UnreadMentionCount     INT              NOT NULL CONSTRAINT DF_CP_UnreadMention DEFAULT (0),
        DraftText              NVARCHAR(MAX)    NULL,
        CONSTRAINT PK_ConversationParticipants PRIMARY KEY (ConversationId, UserId)
    );

    CREATE INDEX IX_CP_UserList ON dbo.ConversationParticipants (UserId, IsArchived, IsPinned DESC, LastReadMessageId) WHERE LeftAt IS NULL;
END;
GO

IF OBJECT_ID('dbo.GroupJoinRequests', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.GroupJoinRequests
    (
        Id                 BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_GroupJoinRequests PRIMARY KEY,
        ConversationId     UNIQUEIDENTIFIER     NOT NULL CONSTRAINT FK_GJR_Conv REFERENCES dbo.Conversations(Id),
        UserId             UNIQUEIDENTIFIER     NOT NULL CONSTRAINT FK_GJR_User REFERENCES dbo.Users(Id),
        RequestedViaInvite BIT                  NOT NULL CONSTRAINT DF_GJR_ViaInvite DEFAULT (1),
        Status             TINYINT              NOT NULL CONSTRAINT DF_GJR_Status DEFAULT (1), -- 1=Pending, 2=Approved, 3=Rejected
        ReviewedBy         UNIQUEIDENTIFIER     NULL,
        CreatedAt          DATETIME2(3)         NOT NULL CONSTRAINT DF_GJR_CreatedAt DEFAULT SYSUTCDATETIME(),
        ReviewedAt         DATETIME2(3)         NULL
    );

    CREATE INDEX IX_GJR_Pending ON dbo.GroupJoinRequests (ConversationId, Status) WHERE Status = 1;
END;
GO
