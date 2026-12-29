-- ============================================================================
-- Phase 4.5 TVP for Atomic Batch Upload of X25519 + ML-KEM/Kyber One-Time PreKeys
-- ============================================================================

IF TYPE_ID('dbo.udtt_PreKeyBatch') IS NULL
    CREATE TYPE dbo.udtt_PreKeyBatch AS TABLE
    (
        KeyType   TINYINT         NOT NULL,
        KeyId     INT             NOT NULL,
        PublicKey VARBINARY(2048) NOT NULL,
        PRIMARY KEY (KeyType, KeyId)
    );
GO
