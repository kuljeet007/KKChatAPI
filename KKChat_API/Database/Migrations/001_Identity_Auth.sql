-- ============================================================================
-- Migration 001: Identity, Authentication, Devices & Refresh Tokens
-- Target: SQL Server (KKChat_DB)
-- ============================================================================

IF OBJECT_ID('dbo.Users', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Users
    (
        Id                UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Users PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
        PhoneNumber       NVARCHAR(20)     NULL,
        CountryCode       NVARCHAR(6)      NULL,
        Email             NVARCHAR(150)    NULL,
        Username          NVARCHAR(32)     NOT NULL,
        PasswordHash      NVARCHAR(512)    NULL,
        DisplayName       NVARCHAR(100)    NOT NULL,
        About             NVARCHAR(200)    NULL,
        AvatarUrl         NVARCHAR(500)    NULL,
        AvatarThumbUrl    NVARCHAR(500)    NULL,
        AvatarBlurHash    NVARCHAR(100)    NULL,
        IsOnline          BIT              NOT NULL CONSTRAINT DF_Users_IsOnline DEFAULT (0),
        LastSeenAt        DATETIME2(3)     NULL,
        IsVerified        BIT              NOT NULL CONSTRAINT DF_Users_IsVerified DEFAULT (0),
        IsActive          BIT              NOT NULL CONSTRAINT DF_Users_IsActive DEFAULT (1),
        IsDeleted         BIT              NOT NULL CONSTRAINT DF_Users_IsDeleted DEFAULT (0),
        CreatedAt         DATETIME2(3)     NOT NULL CONSTRAINT DF_Users_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt         DATETIME2(3)     NOT NULL CONSTRAINT DF_Users_UpdatedAt DEFAULT SYSUTCDATETIME()
    );

    CREATE UNIQUE INDEX UX_Users_Username ON dbo.Users (Username);
    CREATE UNIQUE INDEX UX_Users_PhoneNumber ON dbo.Users (PhoneNumber) WHERE PhoneNumber IS NOT NULL;
    CREATE UNIQUE INDEX UX_Users_Email ON dbo.Users (Email) WHERE Email IS NOT NULL;
    CREATE INDEX IX_Users_DisplayName ON dbo.Users (DisplayName) WHERE IsDeleted = 0;
END;
GO

IF OBJECT_ID('dbo.OtpVerifications', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.OtpVerifications
    (
        Id          BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_OtpVerifications PRIMARY KEY,
        Target      NVARCHAR(150)        NOT NULL,
        CodeHash    CHAR(64)             NOT NULL,
        Purpose     TINYINT              NOT NULL CONSTRAINT CK_Otp_Purpose CHECK (Purpose IN (1, 2, 3)), -- 1=Login, 2=ChangePhone, 3=DeleteAccount
        ExpiresAt   DATETIME2(3)         NOT NULL,
        Attempts    INT                  NOT NULL CONSTRAINT DF_Otp_Attempts DEFAULT (0),
        ConsumedAt  DATETIME2(3)         NULL,
        CreatedAt   DATETIME2(3)         NOT NULL CONSTRAINT DF_Otp_CreatedAt DEFAULT SYSUTCDATETIME()
    );

    CREATE INDEX IX_Otp_Target_Active ON dbo.OtpVerifications (Target, Purpose, ExpiresAt DESC) WHERE ConsumedAt IS NULL;
END;
GO

IF OBJECT_ID('dbo.UserDevices', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.UserDevices
    (
        Id            UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_UserDevices PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
        UserId        UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_UserDevices_Users REFERENCES dbo.Users(Id),
        DeviceName    NVARCHAR(100)    NOT NULL,
        Platform      TINYINT          NOT NULL CONSTRAINT CK_UserDevices_Platform CHECK (Platform IN (1, 2, 3)), -- 1=Android, 2=iOS, 3=Web
        AppVersion    NVARCHAR(24)     NOT NULL CONSTRAINT DF_UserDevices_AppVersion DEFAULT ('1.0.0'),
        PushEngine    TINYINT          NOT NULL CONSTRAINT DF_UserDevices_PushEngine DEFAULT (1), -- 1=MqttKKPush, 2=UnifiedPush, 3=APNs, 4=WebPush
        LastActiveAt  DATETIME2(3)     NOT NULL CONSTRAINT DF_UserDevices_LastActiveAt DEFAULT SYSUTCDATETIME(),
        IsRevoked     BIT              NOT NULL CONSTRAINT DF_UserDevices_IsRevoked DEFAULT (0),
        CreatedAt     DATETIME2(3)     NOT NULL CONSTRAINT DF_UserDevices_CreatedAt DEFAULT SYSUTCDATETIME()
    );

    CREATE INDEX IX_UserDevices_UserId ON dbo.UserDevices (UserId, IsRevoked, LastActiveAt DESC);
END;
GO

IF OBJECT_ID('dbo.RefreshTokens', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.RefreshTokens
    (
        Id                 UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_RefreshTokens PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
        UserId             UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_RefreshTokens_Users REFERENCES dbo.Users(Id),
        DeviceId           UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_RefreshTokens_Devices REFERENCES dbo.UserDevices(Id),
        TokenHash          CHAR(64)         NOT NULL,
        ExpiresAt          DATETIME2(3)     NOT NULL,
        RevokedAt          DATETIME2(3)     NULL,
        ReplacedByTokenId  UNIQUEIDENTIFIER NULL,
        CreatedAt          DATETIME2(3)     NOT NULL CONSTRAINT DF_RefreshTokens_CreatedAt DEFAULT SYSUTCDATETIME()
    );

    CREATE UNIQUE INDEX UX_RefreshTokens_TokenHash ON dbo.RefreshTokens (TokenHash);
    CREATE INDEX IX_RefreshTokens_UserDevice ON dbo.RefreshTokens (UserId, DeviceId) WHERE RevokedAt IS NULL;
END;
GO
