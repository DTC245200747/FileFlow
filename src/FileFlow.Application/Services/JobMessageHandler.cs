using FileFlow.Application.Interfaces;
using FileFlow.Application.Messaging;
using FileFlow.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace FileFlow.Application.Services;

/// <summary>Kiểm tra contract và yêu cầu repository nhận Job Queued một cách idempotent.</summary>
public sealed class JobMessageHandler(
    IJobMessageRepository jobs,
    ILogger<JobMessageHandler> logger) : IJobMessageHandler
{
    public async Task<JobMessageHandlingResult> HandleAsync(
        FileProcessingMessage message,
        CancellationToken cancellationToken)
    {
        if (message.Version != 1 || message.MessageId == Guid.Empty || message.JobId == Guid.Empty ||
            message.FileId == Guid.Empty || !Enum.IsDefined(message.JobType) ||
            message.CreatedAtUtc == default || message.CreatedAtUtc.Kind != DateTimeKind.Utc ||
            message.CorrelationId?.Length > 256 ||
            (message.Parameters.HasValue && message.Parameters.Value.ValueKind != System.Text.Json.JsonValueKind.Object))
        {
            logger.LogWarning("Từ chối message không hợp lệ. MessageId={MessageId}, JobId={JobId}.",
                message.MessageId, message.JobId);
            return JobMessageHandlingResult.Invalid;
        }

        var result = await jobs.TryStartProcessingAsync(message, cancellationToken);
        switch (result)
        {
            case JobMessageHandlingResult.Started:
                logger.LogInformation("Job đã chuyển sang Processing. MessageId={MessageId}, JobId={JobId}.",
                    message.MessageId, message.JobId);
                break;
            case JobMessageHandlingResult.JobNotFound:
                logger.LogWarning("Không tìm thấy Job của message. MessageId={MessageId}, JobId={JobId}.",
                    message.MessageId, message.JobId);
                break;
            case JobMessageHandlingResult.FileNotFound:
                logger.LogWarning("Không tìm thấy File còn hoạt động của Job. MessageId={MessageId}, JobId={JobId}, FileId={FileId}.",
                    message.MessageId, message.JobId, message.FileId);
                break;
            case JobMessageHandlingResult.Invalid:
                logger.LogWarning("Message không khớp Outbox hoặc dữ liệu Job. MessageId={MessageId}, JobId={JobId}.",
                    message.MessageId, message.JobId);
                break;
            case JobMessageHandlingResult.NotReady:
                logger.LogDebug("Job chưa sẵn sàng để consumer nhận. MessageId={MessageId}, JobId={JobId}.",
                    message.MessageId, message.JobId);
                break;
            case JobMessageHandlingResult.AlreadyHandled:
                logger.LogInformation("Bỏ qua message trùng hoặc Job đã rời Queued. MessageId={MessageId}, JobId={JobId}.",
                    message.MessageId, message.JobId);
                break;
        }

        return result;
    }
}
