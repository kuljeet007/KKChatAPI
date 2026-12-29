using KKChat_API.Hubs;
using KKChat_API.Models.DTOs;
using KKChat_API.Repositories;
using Microsoft.AspNetCore.SignalR;

namespace KKChat_API.Services;

/// <summary>
/// Polls due ScheduledMessages atomically via SQL READPAST and dispatches them through SignalR ChatHub.
/// </summary>
public sealed class ScheduledMessageDispatcher(
    IServiceScopeFactory scopeFactory,
    IHubContext<ChatHub> chatHub,
    ILogger<ScheduledMessageDispatcher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var groupRepo = scope.ServiceProvider.GetRequiredService<IGroupFeaturesRepository>();
                var chatRepo = scope.ServiceProvider.GetRequiredService<IChatRepository>();

                var due = await groupRepo.ClaimDueScheduledBatchAsync(25, stoppingToken);
                foreach (var item in due)
                {
                    var sent = await chatRepo.SendMessageAsync(item.SenderId, new SendMessageRequest(
                        ClientMessageId: Guid.NewGuid(),
                        ConversationId: item.ConversationId,
                        Type: item.Type,
                        Body: item.Body,
                        IsSilent: item.IsSilent), stoppingToken);

                    await chatHub.Clients.Group($"conv:{item.ConversationId}").SendAsync("ReceiveMessage", sent, stoppingToken);
                    logger.LogInformation("Dispatched scheduled message {SchedId} -> Msg {MsgId}", item.Id, sent.Id);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Scheduled message poll tick failed.");
            }
        }
    }
}
