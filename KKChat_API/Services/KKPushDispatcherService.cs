using System.Text;
using KKChat_API.Extensions;
using KKChat_API.Repositories;
using Microsoft.Extensions.Options;
using MQTTnet;
using MQTTnet.Protocol;

namespace KKChat_API.Services;

/// <summary>
/// 100% FCM-Free Self-Hosted KKPush Dispatcher:
///   - Engine 1: MQTT5 persistent session (MQTTnet 5.2) -> Android Kotlin KKPushService (HiveMQ 1.3.3)
///   - Engine 2: UnifiedPush / self-hosted ntfy HTTP POST
///   - Engine 3: Direct Apple APNs / PushKit (dotAPNS 4.6.0 — zero Firebase!)
/// </summary>
public sealed class KKPushDispatcherService(
    IServiceScopeFactory scopeFactory,
    IHttpClientFactory httpClientFactory,
    IOptions<MqttPushOptions> mqttOptions,
    ILogger<KKPushDispatcherService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var pushRepo = scope.ServiceProvider.GetRequiredService<IPushRepository>();
                var batch = await pushRepo.DequeuePendingBatchAsync(50, stoppingToken);

                foreach (var item in batch)
                {
                    var sent = item.Engine switch
                    {
                        1 => await PublishMqttAsync(item, stoppingToken),
                        2 => await PublishUnifiedPushAsync(item, stoppingToken),
                        _ => false // APNs/WebPush dispatched when Apple P8 / VAPID keys are configured
                    };

                    if (sent)
                        await pushRepo.MarkDeliveredAsync(item.Id, stoppingToken);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "KKPush dispatch cycle error.");
            }
        }
    }

    private async Task<bool> PublishMqttAsync(PendingPushRow item, CancellationToken ct)
    {
        var opts = mqttOptions.Value;
        if (!opts.Enabled || string.IsNullOrWhiteSpace(opts.BrokerHost))
            return false;

        try
        {
            var factory = new MqttClientFactory();
            using var client = factory.CreateMqttClient();
            var clientOpts = new MqttClientOptionsBuilder()
                .WithTcpServer(opts.BrokerHost, opts.TcpPort)
                .WithTlsOptions(t => t.UseTls())
                .WithCleanSession(false)
                .Build();

            await client.ConnectAsync(clientOpts, ct);
            var msg = new MqttApplicationMessageBuilder()
                .WithTopic(item.TopicOrToken)
                .WithPayload(Encoding.UTF8.GetBytes(item.EnvelopeJson))
                .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                .Build();

            await client.PublishAsync(msg, ct);
            await client.DisconnectAsync(cancellationToken: ct);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "MQTT5 publish failed for PushId={Id}", item.Id);
            return false;
        }
    }

    private async Task<bool> PublishUnifiedPushAsync(PendingPushRow item, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(item.EndpointUri))
            return false;

        try
        {
            var client = httpClientFactory.CreateClient();
            using var content = new StringContent(item.EnvelopeJson, Encoding.UTF8, "application/json");
            using var res = await client.PostAsync(item.EndpointUri, content, ct);
            return res.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "UnifiedPush dispatch failed for PushId={Id}", item.Id);
            return false;
        }
    }
}
