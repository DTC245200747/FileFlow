using FileFlow.Domain.Entities;
using System.Text.Json;

namespace FileFlow.Application.DTOs;

public sealed record CreateJobRequest(Guid FileId, JobType JobType, System.Text.Json.JsonElement? Parameters = null,
    int Priority = 0, string? CorrelationId = null);
public sealed record JobFileDto(Guid Id, string OriginalFileName, string Extension, string ContentType, long SizeBytes);
public sealed record JobLogDto(Guid Id, string EventType, JobStatus? OldStatus, JobStatus? NewStatus, string Message, DateTime CreatedAtUtc);
public sealed record JobDto(Guid Id, Guid FileId, JobFileDto? File, JobType JobType, JobStatus Status,
    JsonElement? Parameters, int Priority, int RetryCount, int MaxRetries, string? ErrorCode, string? ErrorMessage,
    DateTime CreatedAtUtc, DateTime UpdatedAtUtc, DateTime? StartedAtUtc, DateTime? CompletedAtUtc,
    IReadOnlyList<JobLogDto> Logs);
public sealed record JobListItemDto(Guid Id, Guid FileId, string? FileName, JobType JobType,
    JobStatus Status, int Priority, int RetryCount, int MaxRetries, DateTime CreatedAtUtc, DateTime UpdatedAtUtc);
public sealed record JobLogPageDto(IReadOnlyList<JobLogDto> Items, int Page, int PageSize, long TotalCount);
