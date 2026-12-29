-- ============================================================================
-- Users, Contacts & Privacy Stored Procedures
-- ============================================================================

CREATE OR ALTER PROCEDURE dbo.usp_Users_GetById
    @ViewerId UNIQUEIDENTIFIER,
    @TargetId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        u.Id,
        u.Username,
        u.DisplayName,
        PhoneNumber = CASE WHEN @ViewerId = @TargetId THEN u.PhoneNumber ELSE NULL END,
        Email       = CASE WHEN @ViewerId = @TargetId THEN u.Email ELSE NULL END,
        About       = CASE WHEN p.CanSeeAbout = 1 THEN u.About ELSE NULL END,
        AvatarUrl   = CASE WHEN p.CanSeeAvatar = 1 THEN u.AvatarUrl ELSE NULL END,
        AvatarThumbUrl = CASE WHEN p.CanSeeAvatar = 1 THEN u.AvatarThumbUrl ELSE NULL END,
        AvatarBlurHash = CASE WHEN p.CanSeeAvatar = 1 THEN u.AvatarBlurHash ELSE NULL END,
        IsOnline    = CASE WHEN p.CanSeeLastSeen = 1 THEN u.IsOnline ELSE CAST(0 AS BIT) END,
        LastSeenAt  = CASE WHEN p.CanSeeLastSeen = 1 THEN u.LastSeenAt ELSE NULL END,
        u.IsVerified,
        u.CreatedAt
    FROM dbo.Users u
    CROSS APPLY dbo.itvf_GetEffectivePrivacy(@ViewerId, u.Id) p
    WHERE u.Id = @TargetId AND u.IsDeleted = 0;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Users_UpdateProfile
    @UserId      UNIQUEIDENTIFIER,
    @DisplayName NVARCHAR(100),
    @Username    NVARCHAR(32),
    @About       NVARCHAR(200) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    UPDATE dbo.Users
    SET
        DisplayName = @DisplayName,
        Username = LOWER(@Username),
        About = @About,
        UpdatedAt = SYSUTCDATETIME()
    WHERE Id = @UserId AND IsDeleted = 0;

    SELECT Id, Username, DisplayName, PhoneNumber, Email, About, AvatarUrl, AvatarThumbUrl, AvatarBlurHash, IsVerified, UpdatedAt
    FROM dbo.Users
    WHERE Id = @UserId;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Users_UpdateAvatar
    @UserId         UNIQUEIDENTIFIER,
    @AvatarUrl      NVARCHAR(500) = NULL,
    @AvatarThumbUrl NVARCHAR(500) = NULL,
    @AvatarBlurHash NVARCHAR(100) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.Users
    SET AvatarUrl = @AvatarUrl, AvatarThumbUrl = @AvatarThumbUrl, AvatarBlurHash = @AvatarBlurHash, UpdatedAt = SYSUTCDATETIME()
    WHERE Id = @UserId AND IsDeleted = 0;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Users_CheckUsername
    @Username        NVARCHAR(32),
    @ExcludeUserId   UNIQUEIDENTIFIER = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT CAST(CASE WHEN EXISTS (
        SELECT 1 FROM dbo.Users
        WHERE LOWER(Username) = LOWER(@Username)
          AND (@ExcludeUserId IS NULL OR Id <> @ExcludeUserId)
    ) THEN 0 ELSE 1 END AS BIT) AS IsAvailable;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Users_Search
    @ViewerId UNIQUEIDENTIFIER,
    @Query    NVARCHAR(100),
    @Limit    INT = 25
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Term NVARCHAR(102) = N'%' + LOWER(LTRIM(RTRIM(@Query))) + N'%';

    SELECT TOP (@Limit)
        u.Id,
        u.Username,
        u.DisplayName,
        About          = CASE WHEN p.CanSeeAbout = 1 THEN u.About ELSE NULL END,
        AvatarThumbUrl = CASE WHEN p.CanSeeAvatar = 1 THEN u.AvatarThumbUrl ELSE NULL END,
        AvatarBlurHash = CASE WHEN p.CanSeeAvatar = 1 THEN u.AvatarBlurHash ELSE NULL END,
        IsOnline       = CASE WHEN p.CanSeeLastSeen = 1 THEN u.IsOnline ELSE CAST(0 AS BIT) END,
        u.IsVerified
    FROM dbo.Users u
    CROSS APPLY dbo.itvf_GetEffectivePrivacy(@ViewerId, u.Id) p
    WHERE u.IsDeleted = 0
      AND u.Id <> @ViewerId
      AND NOT EXISTS (SELECT 1 FROM dbo.BlockedUsers b WHERE b.BlockerId = u.Id AND b.BlockedId = @ViewerId)
      AND (
            LOWER(u.Username) LIKE @Term
         OR LOWER(u.DisplayName) LIKE @Term
         OR u.PhoneNumber = @Query
      )
    ORDER BY
        CASE WHEN LOWER(u.Username) = LOWER(@Query) THEN 0 ELSE 1 END,
        u.DisplayName;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Contacts_SyncBatch
    @UserId   UNIQUEIDENTIFIER,
    @Contacts dbo.udtt_ContactHashList READONLY
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();

    MERGE dbo.UserContacts AS target
    USING (
        SELECT
            c.PhoneHash,
            c.SavedName,
            u.Id AS MatchedUserId
        FROM @Contacts c
        LEFT JOIN dbo.Users u
            ON u.IsDeleted = 0
           AND u.PhoneNumber IS NOT NULL
           AND LOWER(CONVERT(VARCHAR(64), HASHBYTES('SHA2_256', u.PhoneNumber), 2)) = LOWER(c.PhoneHash)
    ) AS src
    ON target.UserId = @UserId AND target.PhoneHash = src.PhoneHash
    WHEN MATCHED THEN
        UPDATE SET SavedName = src.SavedName, ContactUserId = src.MatchedUserId, UpdatedAt = @Now
    WHEN NOT MATCHED THEN
        INSERT (UserId, PhoneHash, ContactUserId, SavedName, CreatedAt, UpdatedAt)
        VALUES (@UserId, src.PhoneHash, src.MatchedUserId, src.SavedName, @Now, @Now);

    EXEC dbo.usp_Contacts_GetList @UserId = @UserId;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Contacts_GetList
    @UserId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        c.ContactUserId AS UserId,
        c.SavedName,
        c.IsFavorite,
        u.Username,
        u.DisplayName,
        About          = CASE WHEN p.CanSeeAbout = 1 THEN u.About ELSE NULL END,
        AvatarThumbUrl = CASE WHEN p.CanSeeAvatar = 1 THEN u.AvatarThumbUrl ELSE NULL END,
        AvatarBlurHash = CASE WHEN p.CanSeeAvatar = 1 THEN u.AvatarBlurHash ELSE NULL END,
        IsOnline       = CASE WHEN p.CanSeeLastSeen = 1 THEN u.IsOnline ELSE CAST(0 AS BIT) END,
        LastSeenAt     = CASE WHEN p.CanSeeLastSeen = 1 THEN u.LastSeenAt ELSE NULL END
    FROM dbo.UserContacts c
    INNER JOIN dbo.Users u ON u.Id = c.ContactUserId AND u.IsDeleted = 0
    CROSS APPLY dbo.itvf_GetEffectivePrivacy(@UserId, u.Id) p
    WHERE c.UserId = @UserId
    ORDER BY c.IsFavorite DESC, c.SavedName ASC;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Privacy_Get
    @UserId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SELECT
        UserId, LastSeenVisibility, OnlineVisibility, AvatarVisibility, AboutVisibility,
        GroupAddVisibility, ReadReceiptsEnabled, DefaultDisappearingSeconds,
        SilenceUnknownCallers, AlwaysRelayCalls, AntiScreenshotDefault,
        CelebrationSparklesEnabled, UpdatedAt
    FROM dbo.UserPrivacySettings
    WHERE UserId = @UserId;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Privacy_Upsert
    @UserId                     UNIQUEIDENTIFIER,
    @LastSeenVisibility         TINYINT,
    @OnlineVisibility           TINYINT,
    @AvatarVisibility           TINYINT,
    @AboutVisibility            TINYINT,
    @GroupAddVisibility         TINYINT,
    @ReadReceiptsEnabled        BIT,
    @DefaultDisappearingSeconds INT = NULL,
    @SilenceUnknownCallers      BIT,
    @AlwaysRelayCalls           BIT,
    @AntiScreenshotDefault      BIT,
    @CelebrationSparklesEnabled BIT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    MERGE dbo.UserPrivacySettings AS target
    USING (SELECT @UserId AS UserId) AS src
    ON target.UserId = src.UserId
    WHEN MATCHED THEN UPDATE SET
        LastSeenVisibility = @LastSeenVisibility,
        OnlineVisibility = @OnlineVisibility,
        AvatarVisibility = @AvatarVisibility,
        AboutVisibility = @AboutVisibility,
        GroupAddVisibility = @GroupAddVisibility,
        ReadReceiptsEnabled = @ReadReceiptsEnabled,
        DefaultDisappearingSeconds = @DefaultDisappearingSeconds,
        SilenceUnknownCallers = @SilenceUnknownCallers,
        AlwaysRelayCalls = @AlwaysRelayCalls,
        AntiScreenshotDefault = @AntiScreenshotDefault,
        CelebrationSparklesEnabled = @CelebrationSparklesEnabled,
        UpdatedAt = SYSUTCDATETIME()
    WHEN NOT MATCHED THEN INSERT
        (UserId, LastSeenVisibility, OnlineVisibility, AvatarVisibility, AboutVisibility, GroupAddVisibility, ReadReceiptsEnabled, DefaultDisappearingSeconds, SilenceUnknownCallers, AlwaysRelayCalls, AntiScreenshotDefault, CelebrationSparklesEnabled)
    VALUES
        (@UserId, @LastSeenVisibility, @OnlineVisibility, @AvatarVisibility, @AboutVisibility, @GroupAddVisibility, @ReadReceiptsEnabled, @DefaultDisappearingSeconds, @SilenceUnknownCallers, @AlwaysRelayCalls, @AntiScreenshotDefault, @CelebrationSparklesEnabled);

    EXEC dbo.usp_Privacy_Get @UserId = @UserId;
END;
GO
