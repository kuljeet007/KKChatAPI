-- ============================================================================
-- Migration 002: Privacy Settings, Contacts, Blocks & Reports
-- Target: SQL Server (KKChat_DB)
-- ============================================================================

IF OBJECT_ID('dbo.UserPrivacySettings', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.UserPrivacySettings
    (
        UserId                     UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_UserPrivacySettings PRIMARY KEY
                                                    CONSTRAINT FK_UserPrivacy_Users REFERENCES dbo.Users(Id),
        LastSeenVisibility         TINYINT          NOT NULL CONSTRAINT DF_UPS_LastSeen DEFAULT (1),   -- 0=Nobody, 1=Everyone, 2=Contacts
        OnlineVisibility           TINYINT          NOT NULL CONSTRAINT DF_UPS_Online DEFAULT (1),     -- 0=SameAsLastSeen, 1=Everyone
        AvatarVisibility           TINYINT          NOT NULL CONSTRAINT DF_UPS_Avatar DEFAULT (1),
        AboutVisibility            TINYINT          NOT NULL CONSTRAINT DF_UPS_About DEFAULT (1),
        GroupAddVisibility         TINYINT          NOT NULL CONSTRAINT DF_UPS_GroupAdd DEFAULT (1),
        ReadReceiptsEnabled        BIT              NOT NULL CONSTRAINT DF_UPS_ReadReceipts DEFAULT (1),
        DefaultDisappearingSeconds INT              NULL,
        SilenceUnknownCallers      BIT              NOT NULL CONSTRAINT DF_UPS_SilenceUnknown DEFAULT (0),
        AlwaysRelayCalls           BIT              NOT NULL CONSTRAINT DF_UPS_RelayCalls DEFAULT (0),
        AntiScreenshotDefault      BIT              NOT NULL CONSTRAINT DF_UPS_AntiScreenshot DEFAULT (0),
        CelebrationSparklesEnabled BIT              NOT NULL CONSTRAINT DF_UPS_Sparkles DEFAULT (1),
        UpdatedAt                  DATETIME2(3)     NOT NULL CONSTRAINT DF_UPS_UpdatedAt DEFAULT SYSUTCDATETIME()
    );
END;
GO

IF OBJECT_ID('dbo.UserContacts', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.UserContacts
    (
        UserId        UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_UserContacts_Owner REFERENCES dbo.Users(Id),
        PhoneHash     CHAR(64)         NOT NULL,
        ContactUserId UNIQUEIDENTIFIER NULL     CONSTRAINT FK_UserContacts_Target REFERENCES dbo.Users(Id),
        SavedName     NVARCHAR(100)    NOT NULL,
        IsFavorite    BIT              NOT NULL CONSTRAINT DF_UserContacts_Fav DEFAULT (0),
        CreatedAt     DATETIME2(3)     NOT NULL CONSTRAINT DF_UserContacts_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt     DATETIME2(3)     NOT NULL CONSTRAINT DF_UserContacts_UpdatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_UserContacts PRIMARY KEY (UserId, PhoneHash)
    );

    CREATE INDEX IX_UserContacts_Owner_Matched ON dbo.UserContacts (UserId, ContactUserId) WHERE ContactUserId IS NOT NULL;
END;
GO

IF OBJECT_ID('dbo.BlockedUsers', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.BlockedUsers
    (
        BlockerId UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_BlockedUsers_Blocker REFERENCES dbo.Users(Id),
        BlockedId UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_BlockedUsers_Blocked REFERENCES dbo.Users(Id),
        CreatedAt DATETIME2(3)     NOT NULL CONSTRAINT DF_BlockedUsers_CreatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_BlockedUsers PRIMARY KEY (BlockerId, BlockedId),
        CONSTRAINT CK_BlockedUsers_NotSelf CHECK (BlockerId <> BlockedId)
    );
END;
GO

IF OBJECT_ID('dbo.UserReports', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.UserReports
    (
        Id             BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_UserReports PRIMARY KEY,
        ReporterId     UNIQUEIDENTIFIER     NOT NULL CONSTRAINT FK_UserReports_Reporter REFERENCES dbo.Users(Id),
        ReportedUserId UNIQUEIDENTIFIER     NULL     CONSTRAINT FK_UserReports_Reported REFERENCES dbo.Users(Id),
        ConversationId UNIQUEIDENTIFIER     NULL,
        MessageId      BIGINT               NULL,
        Reason         NVARCHAR(100)        NOT NULL,
        Details        NVARCHAR(1000)       NULL,
        Status         TINYINT              NOT NULL CONSTRAINT DF_UserReports_Status DEFAULT (1),
        CreatedAt      DATETIME2(3)         NOT NULL CONSTRAINT DF_UserReports_CreatedAt DEFAULT SYSUTCDATETIME()
    );
END;
GO
