-- ============================================================================
-- Migration 007: Post-Quantum E2EE Key Infrastructure (PQXDH / X25519 + ML-KEM)
-- Target: SQL Server (KKChat_DB)
-- ============================================================================

IF OBJECT_ID('dbo.DeviceIdentityKeys', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.DeviceIdentityKeys
    (
        DeviceId                   UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_DeviceIdentityKeys PRIMARY KEY
                                                    CONSTRAINT FK_DIK_Device REFERENCES dbo.UserDevices(Id),
        UserId                     UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_DIK_User REFERENCES dbo.Users(Id),
        RegistrationId             INT              NOT NULL,
        IdentityKeyPublic          VARBINARY(64)    NOT NULL,
        SignedPreKeyId             INT              NOT NULL,
        SignedPreKeyPublic         VARBINARY(64)    NOT NULL,
        SignedPreKeySignature      VARBINARY(128)   NOT NULL,
        KyberLastResortPreKeyId    INT              NOT NULL,
        KyberLastResortPreKeyPub   VARBINARY(2048)  NOT NULL,
        KyberLastResortSignature   VARBINARY(128)   NOT NULL,
        UpdatedAt                  DATETIME2(3)     NOT NULL CONSTRAINT DF_DIK_UpdatedAt DEFAULT SYSUTCDATETIME()
    );

    CREATE INDEX IX_DIK_UserId ON dbo.DeviceIdentityKeys (UserId);
END;
GO

IF OBJECT_ID('dbo.OneTimePreKeys', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.OneTimePreKeys
    (
        Id         BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_OneTimePreKeys PRIMARY KEY,
        DeviceId   UNIQUEIDENTIFIER     NOT NULL CONSTRAINT FK_OPK_Device REFERENCES dbo.UserDevices(Id),
        KeyType    TINYINT              NOT NULL CONSTRAINT CK_OPK_Type CHECK (KeyType IN (1, 2)), -- 1=X25519, 2=ML-KEM-1024/Kyber
        KeyId      INT                  NOT NULL,
        PublicKey  VARBINARY(2048)      NOT NULL,
        IsConsumed BIT                  NOT NULL CONSTRAINT DF_OPK_Consumed DEFAULT (0),
        ConsumedAt DATETIME2(3)         NULL,
        CreatedAt  DATETIME2(3)         NOT NULL CONSTRAINT DF_OPK_At DEFAULT SYSUTCDATETIME()
    );

    CREATE UNIQUE INDEX UX_OPK_DeviceTypeKeyId ON dbo.OneTimePreKeys (DeviceId, KeyType, KeyId);
    CREATE INDEX IX_OPK_Available ON dbo.OneTimePreKeys (DeviceId, KeyType, IsConsumed) WHERE IsConsumed = 0;
END;
GO
