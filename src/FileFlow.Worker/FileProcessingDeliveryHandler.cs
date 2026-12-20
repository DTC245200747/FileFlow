using System.Text;
using System.Text.Json;
using FileFlow.Application.Messaging;
using FileFlow.Infrastructure.Messaging;
using FileFlow.Application.Processing;
using Microsoft.Extensions.Logging;

namespace FileFlow.Worker;

/// <summary>Giải mã, xử lý message và chỉ ACK sau khi Application đã lưu trạng thái cần thiết.</summary>
public sealed class FileProcessingDeliveryHandler(
    IMessageSerializer serializer,
    IJobMessageHandler jobs,
    JobFileProcessingService processor,
    RabbitMqOptions options,
    ILogger<FileProcessingDeliveryHandler> logger)
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public async Task HandleAsync(
        ReadOnlyMemory<byte> body,
        IMessageDeliveryAcknowledger acknowledger,
        CancellationToken cancellationToken)
    {
        FileProcessingMessage message;
        try
        {
            var payload = StrictUtf8.GetString(body.Span);
            message = serializer.Deserialize<FileProcessingMessage>(payload);
        }
        catch (Exception exception) when (exception is JsonException or DecoderFallbackException or NotSupportedException)
        {
            logger.LogWarning("Từ chối payload RabbitMQ không hợp lệ. ErrorType={ErrorType}.",
                exception.GetType().Name);
            await acknowledger.RejectToDeadLetterAsync(cancellationToken);
            return;
        }

        if (options.PendingJobWaitAttempts is < 1 or > 20 ||
            options.PendingJobWaitDelayMilliseconds is < 1 or > 5000)
            throw new InvalidOperationException("Cấu hình chờ Job Pending của RabbitMQ không hợp lệ.");

        JobMessageHandlingResult result;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                result = await jobs.HandleAsync(message, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError("Không thể ghi nhận message vào PostgreSQL. MessageId={MessageId}, JobId={JobId}, ErrorType={ErrorType}; gửi message tới DLQ.",
                    message.MessageId, message.JobId, exception.GetType().Name);
                await acknowledger.RejectToDeadLetterAsync(cancellationToken);
                return;
            }

            if (result != JobMessageHandlingResult.NotReady || attempt >= options.PendingJobWaitAttempts)
                break;

            // Publisher có thể vừa nhận confirm nhưng chưa kịp commit trạng thái Queued vào PostgreSQL.
            await Task.Delay(options.PendingJobWaitDelayMilliseconds, cancellationToken);
        }

        if (result is JobMessageHandlingResult.Started or JobMessageHandlingResult.AlreadyHandled)
        {
            if (result == JobMessageHandlingResult.Started)
                await processor.ProcessAsync(message.JobId, cancellationToken);
            await acknowledger.AcknowledgeAsync(cancellationToken);
            logger.LogInformation("Đã ACK message. MessageId={MessageId}, JobId={JobId}, Result={Result}.",
                message.MessageId, message.JobId, result);
            return;
        }

        logger.LogWarning("Đưa message không xử lý được vào Dead Letter Queue. MessageId={MessageId}, JobId={JobId}, Result={Result}.",
            message.MessageId, message.JobId, result);
        await acknowledger.RejectToDeadLetterAsync(cancellationToken);
    }
}
