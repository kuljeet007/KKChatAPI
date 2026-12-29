-- ============================================================================
-- Phase 4.5 E2EE Stored Procedures (PQXDH Bundle Upload & Atomic OPK Claim)
-- ============================================================================

CREATE OR ALTER PROCEDURE dbo.usp_E2EE_UploadKeyBundle
    @UserId                   UNIQUEIDENTIFIER,
    @DeviceId                 UNIQUEIDENTIFIER,
    @RegistrationId           INT,
    @IdentityKeyPublic        VARBINARY(64),
    @SignedPreKeyId           INT,
    @SignedPreKeyPublic       VARBINARY(64),
    @SignedPreKeySignature    VARBINARY(128),
    @KyberLastResortPreKeyId  INT,
    @KyberLastResortPreKeyPub VARBINARY(2048),
    @KyberLastResortSignature VARBINARY(128),
    @OneTimePreKeys           dbo.udtt_PreKeyBatch READONLY
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();

    BEGIN TRY
        BEGIN TRAN;

        MERGE dbo.DeviceIdentityKeys AS target
        USING (SELECT @DeviceId AS DeviceId) AS src
        ON target.DeviceId = src.DeviceId
        WHEN MATCHED THEN UPDATE SET
            RegistrationId           = @RegistrationId,
            IdentityKeyPublic        = @IdentityKeyPublic,
            SignedPreKeyId           = @SignedPreKeyId,
            SignedPreKeyPublic       = @SignedPreKeyPublic,
            SignedPreKeySignature    = @SignedPreKeySignature,
            KyberLastResortPreKeyId  = @KyberLastResortPreKeyId,
            KyberLastResortPreKeyPub = @KyberLastResortPreKeyPub,
            KyberLastResortSignature = @KyberLastResortSignature,
            UpdatedAt                = @Now
        WHEN NOT MATCHED THEN INSERT
            (DeviceId, UserId, RegistrationId, IdentityKeyPublic, SignedPreKeyId, SignedPreKeyPublic, SignedPreKeySignature, KyberLastResortPreKeyId, KyberLastResortPreKeyPub, KyberLastResortSignature, UpdatedAt)
        VALUES
            (@DeviceId, @UserId, @RegistrationId, @IdentityKeyPublic, @SignedPreKeyId, @SignedPreKeyPublic, @SignedPreKeySignature, @KyberLastResortPreKeyId, @KyberLastResortPreKeyPub, @KyberLastResortSignature, @Now);

        INSERT INTO dbo.OneTimePreKeys (DeviceId, KeyType, KeyId, PublicKey, CreatedAt)
        SELECT @DeviceId, k.KeyType, k.KeyId, k.PublicKey, @Now
        FROM @OneTimePreKeys k
        WHERE NOT EXISTS (
            SELECT 1 FROM dbo.OneTimePreKeys existing
            WHERE existing.DeviceId = @DeviceId AND existing.KeyType = k.KeyType AND existing.KeyId = k.KeyId
        );

        COMMIT;

        SELECT
            X25519Available = (SELECT COUNT(*) FROM dbo.OneTimePreKeys WHERE DeviceId = @DeviceId AND KeyType = 1 AND IsConsumed = 0),
            KyberAvailable  = (SELECT COUNT(*) FROM dbo.OneTimePreKeys WHERE DeviceId = @DeviceId AND KeyType = 2 AND IsConsumed = 0);
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_E2EE_GetPreKeyCounts
    @DeviceId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SELECT
        X25519Available = (SELECT COUNT(*) FROM dbo.OneTimePreKeys WHERE DeviceId = @DeviceId AND KeyType = 1 AND IsConsumed = 0),
        KyberAvailable  = (SELECT COUNT(*) FROM dbo.OneTimePreKeys WHERE DeviceId = @DeviceId AND KeyType = 2 AND IsConsumed = 0);
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_E2EE_ClaimPreKeyBundle
    @TargetUserId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @ClaimedX TABLE (DeviceId UNIQUEIDENTIFIER, KeyId INT, PublicKey VARBINARY(2048));
    DECLARE @ClaimedK TABLE (DeviceId UNIQUEIDENTIFIER, KeyId INT, PublicKey VARBINARY(2048));

    BEGIN TRY
        BEGIN TRAN;

        -- Atomically claim 1 X25519 OPK per active device
        DECLARE @DeviceId UNIQUEIDENTIFIER;
        DECLARE dev_cur CURSOR LOCAL FAST_FORWARD FOR
            SELECT dik.DeviceId
            FROM dbo.DeviceIdentityKeys dik
            INNER JOIN dbo.UserDevices d ON d.Id = dik.DeviceId AND d.IsRevoked = 0
            WHERE dik.UserId = @TargetUserId;

        OPEN dev_cur;
        FETCH NEXT FROM dev_cur INTO @DeviceId;
        WHILE @@FETCH_STATUS = 0
        BEGIN
            ;WITH NextX AS (
                SELECT TOP (1) * FROM dbo.OneTimePreKeys WITH (UPDLOCK, HOLDLOCK, READPAST)
                WHERE DeviceId = @DeviceId AND KeyType = 1 AND IsConsumed = 0
                ORDER BY Id ASC
            )
            UPDATE NextX SET IsConsumed = 1, ConsumedAt = @Now
            OUTPUT inserted.DeviceId, inserted.KeyId, inserted.PublicKey INTO @ClaimedX;

            ;WITH NextK AS (
                SELECT TOP (1) * FROM dbo.OneTimePreKeys WITH (UPDLOCK, HOLDLOCK, READPAST)
                WHERE DeviceId = @DeviceId AND KeyType = 2 AND IsConsumed = 0
                ORDER BY Id ASC
            )
            UPDATE NextK SET IsConsumed = 1, ConsumedAt = @Now
            OUTPUT inserted.DeviceId, inserted.KeyId, inserted.PublicKey INTO @ClaimedK;

            FETCH NEXT FROM dev_cur INTO @DeviceId;
        END;
        CLOSE dev_cur;
        DEALLOCATE dev_cur;

        COMMIT;

        SELECT
            dik.DeviceId,
            dik.RegistrationId,
            dik.IdentityKeyPublic,
            dik.SignedPreKeyId,
            dik.SignedPreKeyPublic,
            dik.SignedPreKeySignature,
            dik.KyberLastResortPreKeyId,
            dik.KyberLastResortPreKeyPub,
            dik.KyberLastResortSignature,
            x.KeyId     AS OneTimePreKeyId,
            x.PublicKey AS OneTimePreKeyPublic,
            k.KeyId     AS KyberOneTimePreKeyId,
            k.PublicKey AS KyberOneTimePreKeyPublic
        FROM dbo.DeviceIdentityKeys dik
        INNER JOIN dbo.UserDevices d ON d.Id = dik.DeviceId AND d.IsRevoked = 0
        LEFT JOIN @ClaimedX x ON x.DeviceId = dik.DeviceId
        LEFT JOIN @ClaimedK k ON k.DeviceId = dik.DeviceId
        WHERE dik.UserId = @TargetUserId;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO
