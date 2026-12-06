using FileFlow.Application.Interfaces;
using FileFlow.Application.Messaging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FileFlow.Application.Services;

/// <summary>Đẩy Outbox lên broker; chỉ đánh dấu processed sau khi publisher confirm thành công.</summary>
public sealed class OutboxPublishingService(
    IOutboxRepository outbox,
    IMessagePublisher publisher,
    IMessageSerializer serializer,
    IOptions<OutboxPublisherOptions> options,
    ILogger<OutboxPublishingService> logger)
{
    public async Task<int> PublishBatchAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        ValidateOptions(settings);
        var now = DateTime.UtcNow;
        var leaseToken = Guid.NewGuid();
        var claimed = await outbox.ClaimBatchAsync(leaseToken, now,
            now.AddSeconds(settings.LeaseDurationSeconds), settings.BatchSize, cancellationToken);

        foreach (var item in claimed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            FileProcessingMessage message;
            try
            {
                message = serializer.Deserialize<FileProcessingMessage>(item.Payload);
            }
            catch (Exception exception) when (exception is System.Text.Json.JsonException or InvalidOperationException)
            {
                await RecordFailureAsync(item, leaseToken, "Payload không đúng định dạng message.", settings, cancellationToken);
                logger.LogError("Outbox payload không hợp lệ. OutboxId={OutboxId}, MessageId={MessageId}.", item.Id, item.MessageId);
                continue;
            }

            try
            {
                await publisher.PublishAsync(message, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogWarning("Publish thất bại. MessageId={MessageId}, JobId={JobId}, ErrorType={ErrorType}.",
                    item.MessageId, item.JobId, exception.GetType().Name);
                await RecordFailureAsync(item, leaseToken, $"Publish thất bại ({exception.GetType().Name}).",
                    settings, cancellationToken);
                continue;
            }

            // Broker đã xác nhận. Nếu PostgreSQL lỗi tại bước này, lease sẽ hết hạn và message được gửi lại;
            // đây là at-least-once delivery nên consumer giai đoạn sau cần xử lý idempotent theo MessageId.
            var processed = await outbox.MarkPublishedAsync(item.Id, leaseToken, DateTime.UtcNow, cancellationToken);
            if (!processed)
            {
                logger.LogWarning("Lease Outbox đã hết hạn trước khi ghi nhận publisher confirm. MessageId={MessageId}, JobId={JobId}.",
                    item.MessageId, item.JobId);
                continue;
            }

            logger.LogInformation("Publisher confirm nhận được; Outbox đã hoàn tất. MessageId={MessageId}, JobId={JobId}, CorrelationId={CorrelationId}.",
                message.MessageId, message.JobId, message.CorrelationId);
        }

        return claimed.Count;
    }

    private async Task RecordFailureAsync(FileFlow.Domain.Entities.OutboxMessageEntity item, Guid leaseToken,
        string safeError, OutboxPublisherOptions settings, CancellationToken cancellationToken)
    {
        var exponent = Math.Min(item.RetryCount, 20);
        var delaySeconds = Math.Min(settings.MaxRetryDelaySeconds,
            settings.BaseRetryDelaySeconds * Math.Pow(2, exponent));
        var recorded = await outbox.RecordFailureAsync(item.Id, leaseToken, safeError, settings.MaxRetries,
            DateTime.UtcNow, DateTime.UtcNow.AddSeconds(delaySeconds), cancellationToken);
        if (recorded)
            logger.LogWarning("Outbox được lên lịch gửi lại. MessageId={MessageId}, JobId={JobId}, RetryCount={RetryCount}, MaxRetries={MaxRetries}, DelaySeconds={DelaySeconds}.",
                item.MessageId, item.JobId, item.RetryCount + 1, settings.MaxRetries, delaySeconds);
        else
            logger.LogWarning("Không ghi được lỗi Outbox vì lease đã hết hạn. MessageId={MessageId}, JobId={JobId}.", item.MessageId, item.JobId);
    }

    private static void ValidateOptions(OutboxPublisherOptions value)
    {
        if (value.BatchSize is < 1 or > 500 || value.PollIntervalSeconds < 1 ||
            value.LeaseDurationSeconds < 10 || value.MaxRetries < 1 ||
            value.BaseRetryDelaySeconds < 1 || value.MaxRetryDelaySeconds < value.BaseRetryDelaySeconds)
            throw new InvalidOperationException("Cấu hình OutboxPublisher không hợp lệ.");
    }
}
