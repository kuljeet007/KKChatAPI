-- ============================================================================
-- Phase 2 Chat Inline Table-Valued Functions
-- ============================================================================

CREATE OR ALTER FUNCTION dbo.itvf_CanAccessConversation
(
    @UserId         UNIQUEIDENTIFIER,
    @ConversationId UNIQUEIDENTIFIER
)
RETURNS TABLE
AS
RETURN
(
    SELECT cp.ConversationId, cp.UserId, cp.Role
    FROM dbo.ConversationParticipants cp
    INNER JOIN dbo.Conversations c ON c.Id = cp.ConversationId AND c.IsDeleted = 0
    WHERE cp.UserId = @UserId
      AND cp.ConversationId = @ConversationId
      AND cp.LeftAt IS NULL
);
GO

CREATE OR ALTER FUNCTION dbo.itvf_GetMessageInfo
(
    @MessageId BIGINT
)
RETURNS TABLE
AS
RETURN
(
    SELECT
        r.MessageId,
        r.UserId,
        u.DisplayName,
        u.Username,
        u.AvatarThumbUrl,
        r.DeliveredAt,
        r.ReadAt,
        r.PlayedAt
    FROM dbo.MessageReceipts r
    INNER JOIN dbo.Users u ON u.Id = r.UserId
    WHERE r.MessageId = @MessageId
);
GO
