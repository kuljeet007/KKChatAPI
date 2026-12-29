using KKChat_API.Repositories;

namespace KKChat_API.Services;

/// <summary>
/// Hourly maintenance worker enforcing disappearing messages, OTP/token expiry & old push cleanup.
/// </summary>
public sealed class CleanupBackgroundWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<CleanupBackgroundWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var pushRepo = scope.ServiceProvider.GetRequiredService<IPushRepository>();
                await pushRepo.PurgeExpiredDataAsync(stoppingToken);
                logger.LogInformation("Completed scheduled KKChat DB cleanup cycle.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "CleanupBackgroundWorker tick failed.");
            }
        }
    }
}
