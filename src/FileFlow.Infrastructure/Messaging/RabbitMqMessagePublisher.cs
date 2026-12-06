using FileFlow.Application.Messaging;
using RabbitMQ.Client;
using Microsoft.Extensions.Logging;

namespace FileFlow.Infrastructure.Messaging;

/// <summary>Dùng connection dùng chung và channel riêng cho mỗi publish để tránh ghi đồng thời lên IChannel.</summary>
public sealed class RabbitMqMessagePublisher(
    IRabbitMqConnectionProvider connections,
    IMessageSerializer serializer,
    RabbitMqOptions options,
    ILogger<RabbitMqMessagePublisher> logger) : IMessagePublisher
{
    public async Task PublishAsync(FileProcessingMessage message, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(options.PublishTimeoutSeconds));
        var connection = await connections.GetConnectionAsync(timeout.Token);
        var channelOptions = new CreateChannelOptions(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true);
        await using var channel = await connection.CreateChannelAsync(channelOptions, timeout.Token);

        var properties = new BasicProperties
        {
            ContentType = "application/json",
            MessageId = message.MessageId.ToString("D"),
            CorrelationId = message.CorrelationId,
            Type = nameof(FileProcessingMessage),
            Persistent = true,
            Headers = new Dictionary<string, object?>
            {
                ["contract-version"] = message.Version,
                ["job-id"] = message.JobId.ToString("D")
            }
        };
        var payload = System.Text.Encoding.UTF8.GetBytes(serializer.Serialize(message));

        try
        {
            await channel.BasicPublishAsync(exchange: options.Exchange, routingKey: options.RoutingKey,
                mandatory: true, basicProperties: properties, body: payload, cancellationToken: timeout.Token);
            logger.LogInformation("Message publish được RabbitMQ xác nhận. MessageId={MessageId}, JobId={JobId}, CorrelationId={CorrelationId}.",
                message.MessageId, message.JobId, message.CorrelationId);
        }
        catch (Exception exception)
        {
            logger.LogWarning("RabbitMQ không xác nhận message. MessageId={MessageId}, JobId={JobId}, ErrorType={ErrorType}.",
                message.MessageId, message.JobId, exception.GetType().Name);
            throw;
        }
    }
}
