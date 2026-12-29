-- ============================================================================
-- User-Defined Table Types (TVPs) for High-Performance Batch Operations
-- ============================================================================

IF TYPE_ID('dbo.udtt_GuidList') IS NULL
    CREATE TYPE dbo.udtt_GuidList AS TABLE
    (
        ItemId UNIQUEIDENTIFIER NOT NULL PRIMARY KEY
    );
GO

IF TYPE_ID('dbo.udtt_BigIntList') IS NULL
    CREATE TYPE dbo.udtt_BigIntList AS TABLE
    (
        ItemId BIGINT NOT NULL PRIMARY KEY
    );
GO

IF TYPE_ID('dbo.udtt_ContactHashList') IS NULL
    CREATE TYPE dbo.udtt_ContactHashList AS TABLE
    (
        PhoneHash CHAR(64)      NOT NULL PRIMARY KEY,
        SavedName NVARCHAR(100) NOT NULL
    );
GO
