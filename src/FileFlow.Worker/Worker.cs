namespace FileFlow.Worker;

/// <summary>
/// Worker nền chuyên publish các bản ghi Outbox đã commit lên RabbitMQ.
/// </summary>
public class Worker(
    IServiceScopeFactory scopeFactory,
    FileFlow.Infrastructure.Messaging.IRabbitMqConnectionProvider connections,
    Microsoft.Extensions.Options.IOptions<FileFlow.Application.Services.OutboxPublisherOptions> options,
    ILogger<Worker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Outbox publisher đã khởi động.");
        while (!stoppingToken.IsCancellationRequested)
        {
            var processed = 0;
            try
            {
                // Khai báo kết nối/topology ngay cả khi Outbox đang rỗng.
                await connections.GetConnectionAsync(stoppingToken);
                await using var scope = scopeFactory.CreateAsyncScope();
                var publisher = scope.ServiceProvider.GetRequiredService<FileFlow.Application.Services.OutboxPublishingService>();
                processed = await publisher.PublishBatchAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError("Outbox publisher gặp lỗi tạm thời. ErrorType={ErrorType}; batch sẽ được thử lại.", exception.GetType().Name);
            }

            if (processed == 0)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(options.Value.PollIntervalSeconds), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }

        logger.LogInformation("Outbox publisher đang dừng.");
    }
}
