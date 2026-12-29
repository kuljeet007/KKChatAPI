-- ============================================================================
-- Migration 005: Chunked Upload Sessions & Official Sticker Packs
-- Target: SQL Server (KKChat_DB)
-- ============================================================================

IF OBJECT_ID('dbo.UploadSessions', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.UploadSessions
    (
        Id              UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_UploadSessions PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
        UserId          UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_UploadSessions_User REFERENCES dbo.Users(Id),
        FileName        NVARCHAR(255)    NOT NULL,
        MimeType        NVARCHAR(100)    NOT NULL,
        TotalSizeBytes  BIGINT           NOT NULL CONSTRAINT CK_Upload_Size CHECK (TotalSizeBytes > 0 AND TotalSizeBytes <= 2147483648), -- up to 2GB
        TotalChunks     INT              NOT NULL CONSTRAINT CK_Upload_Chunks CHECK (TotalChunks >= 1),
        ReceivedChunks  INT              NOT NULL CONSTRAINT DF_Upload_Received DEFAULT (0),
        TempFolder      NVARCHAR(300)    NOT NULL,
        Status          TINYINT          NOT NULL CONSTRAINT DF_Upload_Status DEFAULT (1), -- 1=InProgress, 2=Completed, 3=Expired
        FinalStorageKey NVARCHAR(500)    NULL,
        ExpiresAt       DATETIME2(3)     NOT NULL,
        CreatedAt       DATETIME2(3)     NOT NULL CONSTRAINT DF_Upload_CreatedAt DEFAULT SYSUTCDATETIME()
    );

    CREATE INDEX IX_UploadSessions_Expiry ON dbo.UploadSessions (ExpiresAt) WHERE Status = 1;
END;
GO

IF OBJECT_ID('dbo.StickerPacks', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.StickerPacks
    (
        Id         UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_StickerPacks PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
        Name       NVARCHAR(80)     NOT NULL,
        Author     NVARCHAR(80)     NOT NULL,
        CoverUrl   NVARCHAR(500)    NULL,
        IsOfficial BIT              NOT NULL CONSTRAINT DF_SP_Official DEFAULT (1),
        SortOrder  INT              NOT NULL CONSTRAINT DF_SP_Sort DEFAULT (0),
        CreatedAt  DATETIME2(3)     NOT NULL CONSTRAINT DF_SP_Created DEFAULT SYSUTCDATETIME()
    );
END;
GO

IF OBJECT_ID('dbo.Stickers', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Stickers
    (
        Id         UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Stickers PRIMARY KEY DEFAULT NEWSEQUENTIALID(),
        PackId     UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Stickers_Pack REFERENCES dbo.StickerPacks(Id),
        Url        NVARCHAR(500)    NOT NULL,
        EmojiTag   NVARCHAR(16)     NOT NULL,
        IsAnimated BIT              NOT NULL CONSTRAINT DF_Stickers_Anim DEFAULT (0),
        SortOrder  INT              NOT NULL CONSTRAINT DF_Stickers_Sort DEFAULT (0)
    );

    CREATE INDEX IX_Stickers_Pack ON dbo.Stickers (PackId, SortOrder);
END;
GO
