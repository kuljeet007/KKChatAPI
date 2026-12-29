-- ============================================================================
-- Reusable SQL Functions (Scalar & Inline Table-Valued Functions)
-- ============================================================================

CREATE OR ALTER FUNCTION dbo.fn_BuildDirectKey
(
    @UserA UNIQUEIDENTIFIER,
    @UserB UNIQUEIDENTIFIER
)
RETURNS NVARCHAR(80)
WITH SCHEMABINDING
AS
BEGIN
    DECLARE @A NVARCHAR(36) = CONVERT(NVARCHAR(36), @UserA);
    DECLARE @B NVARCHAR(36) = CONVERT(NVARCHAR(36), @UserB);
    RETURN CASE WHEN @A <= @B THEN @A + N':' + @B ELSE @B + N':' + @A END;
END;
GO

CREATE OR ALTER FUNCTION dbo.itvf_GetEffectivePrivacy
(
    @ViewerId UNIQUEIDENTIFIER,
    @TargetId UNIQUEIDENTIFIER
)
RETURNS TABLE
AS
RETURN
(
    SELECT
        CanSeeLastSeen = CAST(CASE
            WHEN @ViewerId = @TargetId THEN 1
            WHEN EXISTS (SELECT 1 FROM dbo.BlockedUsers b WHERE (b.BlockerId = @TargetId AND b.BlockedId = @ViewerId) OR (b.BlockerId = @ViewerId AND b.BlockedId = @TargetId)) THEN 0
            WHEN ISNULL(p.LastSeenVisibility, 1) = 1 THEN 1
            WHEN ISNULL(p.LastSeenVisibility, 1) = 2 AND EXISTS (SELECT 1 FROM dbo.UserContacts c WHERE c.UserId = @TargetId AND c.ContactUserId = @ViewerId) THEN 1
            ELSE 0
        END AS BIT),
        CanSeeAvatar = CAST(CASE
            WHEN @ViewerId = @TargetId THEN 1
            WHEN EXISTS (SELECT 1 FROM dbo.BlockedUsers b WHERE b.BlockerId = @TargetId AND b.BlockedId = @ViewerId) THEN 0
            WHEN ISNULL(p.AvatarVisibility, 1) = 1 THEN 1
            WHEN ISNULL(p.AvatarVisibility, 1) = 2 AND EXISTS (SELECT 1 FROM dbo.UserContacts c WHERE c.UserId = @TargetId AND c.ContactUserId = @ViewerId) THEN 1
            ELSE 0
        END AS BIT),
        CanSeeAbout = CAST(CASE
            WHEN @ViewerId = @TargetId THEN 1
            WHEN EXISTS (SELECT 1 FROM dbo.BlockedUsers b WHERE b.BlockerId = @TargetId AND b.BlockedId = @ViewerId) THEN 0
            WHEN ISNULL(p.AboutVisibility, 1) = 1 THEN 1
            WHEN ISNULL(p.AboutVisibility, 1) = 2 AND EXISTS (SELECT 1 FROM dbo.UserContacts c WHERE c.UserId = @TargetId AND c.ContactUserId = @ViewerId) THEN 1
            ELSE 0
        END AS BIT)
    FROM dbo.Users u
    LEFT JOIN dbo.UserPrivacySettings p ON p.UserId = u.Id
    WHERE u.Id = @TargetId
);
GO
