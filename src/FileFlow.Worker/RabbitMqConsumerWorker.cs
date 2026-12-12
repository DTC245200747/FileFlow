using FileFlow.Infrastructure.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace FileFlow.Worker;

/// <summary>Hosted Service consume queue bằng manual ACK; RabbitMQ.Client tự phục hồi connection/channel/consumer.</summary>
public sealed class RabbitMqConsumerWorker(
    IServiceScopeFactory scopeFactory,
    IRabbitMqConnectionProvider connections,
    RabbitMqOptions options,
    ILogger<RabbitMqConsumerWorker> logger) : BackgroundService
{
    private readonly SemaphoreSlim _channelCommandLock = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("RabbitMQ Consumer đang khởi động. Queue={Queue}.", options.Queue);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                ValidateOptions();
                var connection = await connections.GetConnectionAsync(stoppingToken);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
                await channel.BasicQosAsync(0, options.PrefetchCount, global: false,
                    cancellationToken: stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, delivery) =>
                {
                    // RabbitMQ.Client chỉ mượn buffer body trong thời gian callback; copy trước khi await.
                    var body = delivery.Body.ToArray();
                    var acknowledger = new RabbitMqDeliveryAcknowledger(
                        channel, delivery.DeliveryTag, _channelCommandLock);
                    try
                    {
                        await using var scope = scopeFactory.CreateAsyncScope();
                        var handler = scope.ServiceProvider.GetRequiredService<FileProcessingDeliveryHandler>();
                        await handler.HandleAsync(body, acknowledger, stoppingToken);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        // Không ACK khi dừng; đóng channel để RabbitMQ đưa delivery đang chờ về queue.
                    }
                    catch (Exception exception)
                    {
                        logger.LogError("Consumer không hoàn tất delivery. DeliveryTag={DeliveryTag}, ErrorType={ErrorType}.",
                            delivery.DeliveryTag, exception.GetType().Name);
                        try
                        {
                            await acknowledger.RejectToDeadLetterAsync(stoppingToken);
                        }
                        catch (Exception rejectException)
                        {
                            logger.LogWarning("Không thể reject delivery; broker sẽ redeliver khi channel phục hồi. DeliveryTag={DeliveryTag}, ErrorType={ErrorType}.",
                                delivery.DeliveryTag, rejectException.GetType().Name);
                        }
                    }
                };

                var consumerTag = await channel.BasicConsumeAsync(
                    queue: options.Queue,
                    autoAck: false,
                    consumer: consumer,
                    cancellationToken: stoppingToken);
                logger.LogInformation("RabbitMQ Consumer đã đăng ký. Queue={Queue}, ConsumerTag={ConsumerTag}, Prefetch={Prefetch}, Concurrency={Concurrency}.",
                    options.Queue, consumerTag, options.PrefetchCount, options.ConsumerConcurrency);

                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    // Tiếp tục xuống finally để gửi BasicCancel trước khi dispose channel.
                }
                finally
                {
                    if (channel.IsOpen)
                    {
                        using var cancelTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                        var lockAcquired = false;
                        try
                        {
                            await _channelCommandLock.WaitAsync(cancelTimeout.Token);
                            lockAcquired = true;
                            if (channel.IsOpen)
                                await channel.BasicCancelAsync(consumerTag, cancellationToken: cancelTimeout.Token);
                        }
                        catch (Exception exception)
                        {
                            logger.LogDebug("Không thể hủy consumer RabbitMQ một cách tường minh khi shutdown. ErrorType={ErrorType}.",
                                exception.GetType().Name);
                        }
                        finally
                        {
                            if (lockAcquired)
                                _channelCommandLock.Release();
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError("RabbitMQ Consumer không thể kết nối hoặc đăng ký. ErrorType={ErrorType}; sẽ thử lại.",
                    exception.GetType().Name);
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(options.ReconnectDelaySeconds), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }

        logger.LogInformation("RabbitMQ Consumer đã dừng.");
    }

    private void ValidateOptions()
    {
        if (options.PrefetchCount is < 1 or > 500 || options.ConsumerConcurrency is < 1 or > 64 ||
            options.ConsumerConcurrency > options.PrefetchCount ||
            options.ReconnectDelaySeconds is < 1 or > 300)
            throw new InvalidOperationException("Cấu hình RabbitMQ Consumer không hợp lệ.");
    }

    private sealed class RabbitMqDeliveryAcknowledger(
        IChannel channel,
        ulong deliveryTag,
        SemaphoreSlim commandLock) : IMessageDeliveryAcknowledger
    {
        public Task AcknowledgeAsync(CancellationToken cancellationToken) =>
            ExecuteAsync(() => channel.BasicAckAsync(deliveryTag, multiple: false,
                cancellationToken: cancellationToken), cancellationToken);

        public Task RejectToDeadLetterAsync(CancellationToken cancellationToken) =>
            ExecuteAsync(() => channel.BasicRejectAsync(deliveryTag, requeue: false,
                cancellationToken: cancellationToken), cancellationToken);

        private async Task ExecuteAsync(Func<ValueTask> command, CancellationToken cancellationToken)
        {
            await commandLock.WaitAsync(cancellationToken);
            try
            {
                if (!channel.IsOpen)
                    throw new InvalidOperationException("RabbitMQ channel đã đóng; delivery sẽ được broker redeliver.");
                await command();
            }
            finally
            {
                commandLock.Release();
            }
        }
    }
}
