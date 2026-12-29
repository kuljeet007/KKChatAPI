-- ============================================================================
-- Auth Stored Procedures (OTP, Register, Login, Device Sessions, Refresh)
-- ============================================================================

CREATE OR ALTER PROCEDURE dbo.usp_Auth_CreateOtp
    @Target    NVARCHAR(150),
    @CodeHash  CHAR(64),
    @Purpose   TINYINT,
    @ExpiresAt DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- Invalidate previous active OTPs for same target & purpose
    UPDATE dbo.OtpVerifications
    SET ConsumedAt = SYSUTCDATETIME()
    WHERE Target = @Target AND Purpose = @Purpose AND ConsumedAt IS NULL;

    INSERT INTO dbo.OtpVerifications (Target, CodeHash, Purpose, ExpiresAt)
    VALUES (@Target, @CodeHash, @Purpose, @ExpiresAt);

    SELECT SCOPE_IDENTITY() AS OtpId;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Auth_VerifyAndConsumeOtp
    @Target   NVARCHAR(150),
    @CodeHash CHAR(64),
    @Purpose  TINYINT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @OtpId BIGINT;
    DECLARE @StoredHash CHAR(64);
    DECLARE @Attempts INT;
    DECLARE @ExpiresAt DATETIME2(3);

    BEGIN TRY
        BEGIN TRAN;

        SELECT TOP (1)
            @OtpId = Id,
            @StoredHash = CodeHash,
            @Attempts = Attempts,
            @ExpiresAt = ExpiresAt
        FROM dbo.OtpVerifications WITH (UPDLOCK, HOLDLOCK)
        WHERE Target = @Target AND Purpose = @Purpose AND ConsumedAt IS NULL
        ORDER BY Id DESC;

        IF @OtpId IS NULL
        BEGIN
            COMMIT;
            SELECT CAST(0 AS BIT) AS IsValid, N'OTP_NOT_FOUND' AS Reason;
            RETURN;
        END;

        IF @ExpiresAt < @Now
        BEGIN
            UPDATE dbo.OtpVerifications SET ConsumedAt = @Now WHERE Id = @OtpId;
            COMMIT;
            SELECT CAST(0 AS BIT) AS IsValid, N'OTP_EXPIRED' AS Reason;
            RETURN;
        END;

        IF @Attempts >= 5
        BEGIN
            UPDATE dbo.OtpVerifications SET ConsumedAt = @Now WHERE Id = @OtpId;
            COMMIT;
            SELECT CAST(0 AS BIT) AS IsValid, N'OTP_LOCKED' AS Reason;
            RETURN;
        END;

        IF @StoredHash <> @CodeHash
        BEGIN
            UPDATE dbo.OtpVerifications SET Attempts = Attempts + 1 WHERE Id = @OtpId;
            COMMIT;
            SELECT CAST(0 AS BIT) AS IsValid, N'OTP_INVALID' AS Reason;
            RETURN;
        END;

        UPDATE dbo.OtpVerifications SET ConsumedAt = @Now WHERE Id = @OtpId;
        COMMIT;
        SELECT CAST(1 AS BIT) AS IsValid, N'OK' AS Reason;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Auth_RegisterUser
    @PhoneNumber  NVARCHAR(20) = NULL,
    @CountryCode  NVARCHAR(6)  = NULL,
    @Email        NVARCHAR(150) = NULL,
    @Username     NVARCHAR(32),
    @PasswordHash NVARCHAR(512) = NULL,
    @DisplayName  NVARCHAR(100),
    @IsVerified   BIT = 0
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @NewId UNIQUEIDENTIFIER = NEWID();
    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();

    BEGIN TRY
        BEGIN TRAN;

        INSERT INTO dbo.Users
            (Id, PhoneNumber, CountryCode, Email, Username, PasswordHash, DisplayName, About, IsVerified, CreatedAt, UpdatedAt)
        VALUES
            (@NewId, @PhoneNumber, @CountryCode, @Email, LOWER(@Username), @PasswordHash, @DisplayName, N'Hey there! I am using KKChat', @IsVerified, @Now, @Now);

        INSERT INTO dbo.UserPrivacySettings (UserId, UpdatedAt)
        VALUES (@NewId, @Now);

        COMMIT;

        SELECT Id, PhoneNumber, CountryCode, Email, Username, DisplayName, About, AvatarUrl, AvatarThumbUrl, AvatarBlurHash, IsVerified, CreatedAt
        FROM dbo.Users
        WHERE Id = @NewId;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Auth_GetUserForLogin
    @Identifier NVARCHAR(150)
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Clean NVARCHAR(150) = LOWER(LTRIM(RTRIM(@Identifier)));

    SELECT TOP (1)
        Id, PhoneNumber, CountryCode, Email, Username, PasswordHash, DisplayName, About,
        AvatarUrl, AvatarThumbUrl, AvatarBlurHash, IsVerified, IsActive, IsDeleted
    FROM dbo.Users
    WHERE IsDeleted = 0
      AND (
            LOWER(Username) = @Clean
         OR LOWER(Email) = @Clean
         OR PhoneNumber = @Identifier
      );
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Auth_CreateDeviceSession
    @UserId            UNIQUEIDENTIFIER,
    @DeviceId          UNIQUEIDENTIFIER = NULL,
    @DeviceName        NVARCHAR(100),
    @Platform          TINYINT,
    @AppVersion        NVARCHAR(24),
    @RefreshTokenHash  CHAR(64),
    @ExpiresAt         DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @ActualDeviceId UNIQUEIDENTIFIER = ISNULL(@DeviceId, NEWID());

    BEGIN TRY
        BEGIN TRAN;

        IF EXISTS (SELECT 1 FROM dbo.UserDevices WHERE Id = @ActualDeviceId AND UserId = @UserId)
        BEGIN
            UPDATE dbo.UserDevices
            SET DeviceName = @DeviceName, Platform = @Platform, AppVersion = @AppVersion, IsRevoked = 0, LastActiveAt = @Now
            WHERE Id = @ActualDeviceId;
        END
        ELSE
        BEGIN
            SET @ActualDeviceId = NEWID();
            INSERT INTO dbo.UserDevices (Id, UserId, DeviceName, Platform, AppVersion, LastActiveAt, CreatedAt)
            VALUES (@ActualDeviceId, @UserId, @DeviceName, @Platform, @AppVersion, @Now, @Now);
        END;

        UPDATE dbo.RefreshTokens
        SET RevokedAt = @Now
        WHERE DeviceId = @ActualDeviceId AND RevokedAt IS NULL;

        INSERT INTO dbo.RefreshTokens (UserId, DeviceId, TokenHash, ExpiresAt, CreatedAt)
        VALUES (@UserId, @ActualDeviceId, @RefreshTokenHash, @ExpiresAt, @Now);

        COMMIT;
        SELECT @ActualDeviceId AS DeviceId;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Auth_RotateRefreshToken
    @OldTokenHash NVARCHAR(64),
    @NewTokenHash CHAR(64),
    @NewExpiresAt DATETIME2(3)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @OldId UNIQUEIDENTIFIER, @UserId UNIQUEIDENTIFIER, @DeviceId UNIQUEIDENTIFIER;
    DECLARE @ExpiresAt DATETIME2(3), @RevokedAt DATETIME2(3), @DeviceRevoked BIT;
    DECLARE @NewId UNIQUEIDENTIFIER = NEWID();

    BEGIN TRY
        BEGIN TRAN;

        SELECT
            @OldId = rt.Id,
            @UserId = rt.UserId,
            @DeviceId = rt.DeviceId,
            @ExpiresAt = rt.ExpiresAt,
            @RevokedAt = rt.RevokedAt,
            @DeviceRevoked = d.IsRevoked
        FROM dbo.RefreshTokens rt WITH (UPDLOCK, HOLDLOCK)
        INNER JOIN dbo.UserDevices d ON d.Id = rt.DeviceId
        WHERE rt.TokenHash = @OldTokenHash;

        IF @OldId IS NULL OR @DeviceRevoked = 1 OR @ExpiresAt < @Now
        BEGIN
            COMMIT;
            SELECT CAST(0 AS BIT) AS IsValid, N'TOKEN_INVALID' AS Reason, CAST(NULL AS UNIQUEIDENTIFIER) AS UserId, CAST(NULL AS UNIQUEIDENTIFIER) AS DeviceId, CAST(NULL AS NVARCHAR(32)) AS Username;
            RETURN;
        END;

        -- Reuse detection: if an already-revoked token is presented, revoke the entire device session!
        IF @RevokedAt IS NOT NULL
        BEGIN
            UPDATE dbo.UserDevices SET IsRevoked = 1 WHERE Id = @DeviceId;
            UPDATE dbo.RefreshTokens SET RevokedAt = @Now WHERE DeviceId = @DeviceId AND RevokedAt IS NULL;
            COMMIT;
            SELECT CAST(0 AS BIT) AS IsValid, N'TOKEN_REUSED' AS Reason, CAST(NULL AS UNIQUEIDENTIFIER) AS UserId, CAST(NULL AS UNIQUEIDENTIFIER) AS DeviceId, CAST(NULL AS NVARCHAR(32)) AS Username;
            RETURN;
        END;

        INSERT INTO dbo.RefreshTokens (Id, UserId, DeviceId, TokenHash, ExpiresAt, CreatedAt)
        VALUES (@NewId, @UserId, @DeviceId, @NewTokenHash, @NewExpiresAt, @Now);

        UPDATE dbo.RefreshTokens
        SET RevokedAt = @Now, ReplacedByTokenId = @NewId
        WHERE Id = @OldId;

        UPDATE dbo.UserDevices
        SET LastActiveAt = @Now
        WHERE Id = @DeviceId;

        DECLARE @Username NVARCHAR(32);
        SELECT @Username = Username FROM dbo.Users WHERE Id = @UserId;

        COMMIT;
        SELECT CAST(1 AS BIT) AS IsValid, N'OK' AS Reason, @UserId AS UserId, @DeviceId AS DeviceId, @Username AS Username;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Auth_GetDevices
    @UserId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Id, DeviceName, Platform, AppVersion, PushEngine, LastActiveAt, IsRevoked, CreatedAt
    FROM dbo.UserDevices
    WHERE UserId = @UserId AND IsRevoked = 0
    ORDER BY LastActiveAt DESC;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Auth_RevokeDevice
    @UserId   UNIQUEIDENTIFIER,
    @DeviceId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    UPDATE dbo.UserDevices SET IsRevoked = 1 WHERE Id = @DeviceId AND UserId = @UserId;
    UPDATE dbo.RefreshTokens SET RevokedAt = @Now WHERE DeviceId = @DeviceId AND UserId = @UserId AND RevokedAt IS NULL;
    SELECT @@ROWCOUNT AS Affected;
END;
GO
