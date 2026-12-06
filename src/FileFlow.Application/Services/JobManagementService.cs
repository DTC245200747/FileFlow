using System.Text.Json;
using FileFlow.Application.DTOs;
using FileFlow.Application.Interfaces;
using FileFlow.Application.Messaging;
using FileFlow.Domain.Entities;
using Microsoft.Extensions.Options;

namespace FileFlow.Application.Services;

public sealed class JobManagementService(
    IJobRepository jobs,
    IFileRepository files,
    IMessageSerializer serializer,
    IOptions<JobOptions> options) : IJobManagementService
{
    public async Task<JobDto> CreateAsync(CreateJobRequest request, CancellationToken cancellationToken)
    {
        if (request.FileId == Guid.Empty)
            throw new FileFlowException("invalid_file_id", "FileId không hợp lệ.", 400);
        if (!Enum.IsDefined(request.JobType))
            throw new FileFlowException("invalid_job_type", "JobType không được hỗ trợ.", 400);
        if (request.Priority is < -10 or > 10)
            throw new FileFlowException("invalid_priority", "Priority phải nằm trong khoảng -10 đến 10.", 400);
        if (options.Value.DefaultMaxRetries < 0)
            throw new InvalidOperationException("Jobs:DefaultMaxRetries không được âm.");

        string? parameters = null;
        if (request.Parameters is { } supplied)
        {
            if (supplied.ValueKind != JsonValueKind.Object)
                throw new FileFlowException("invalid_parameters", "Parameters phải là một JSON object.", 400);
            parameters = supplied.GetRawText();
            if (parameters.Length > 4000)
                throw new FileFlowException("invalid_parameters", "Parameters không được vượt quá 4000 ký tự.", 400);
        }

        var file = await files.GetByIdAsync(request.FileId, includeDeleted: false, tracking: false, cancellationToken);
        if (file is null)
            throw new FileFlowException("file_not_found", "Không tìm thấy tệp hoặc tệp đã bị xóa.", 404);

        var now = DateTime.UtcNow;
        var jobId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        var job = new JobEntity(jobId, file.Id, request.JobType, parameters, request.Priority,
            options.Value.DefaultMaxRetries, now);
        job.Logs.Add(new JobLogEntity(Guid.NewGuid(), job.Id, "Created", null, JobStatus.Pending,
            "Công việc được tạo và đang chờ xử lý.", now));
        System.Text.Json.JsonElement? messageParameters = request.Parameters is { } requestParameters
            ? requestParameters.Clone()
            : null;
        var message = new FileProcessingMessage(1, messageId, job.Id, file.Id, request.JobType,
            messageParameters, now, request.CorrelationId);
        var outbox = new OutboxMessageEntity(Guid.NewGuid(), messageId, job.Id,
            nameof(FileProcessingMessage), serializer.Serialize(message), now);

        // EF Core lưu Job, log tạo và Outbox trong cùng transaction PostgreSQL.
        await jobs.AddAsync(job, outbox, cancellationToken);
        await jobs.SaveChangesAsync(cancellationToken);
        return ToDto(job);
    }

    public async Task<PagedResult<JobListItemDto>> GetPageAsync(int page, int pageSize, JobStatus? status,
        JobType? jobType, Guid? fileId, string? search, bool newestFirst, CancellationToken cancellationToken)
    {
        ValidatePagination(page, pageSize);
        ValidateEnum(status, "status");
        ValidateEnum(jobType, "jobType");
        if (search?.Length > 255)
            throw new FileFlowException("invalid_search", "Từ khóa tìm kiếm không được vượt quá 255 ký tự.", 400);
        var result = await jobs.GetPageAsync((page - 1) * pageSize, pageSize, status, jobType, fileId,
            search, newestFirst, cancellationToken);
        return new PagedResult<JobListItemDto>(result.Items.Select(ToListItem).ToArray(), page, pageSize, result.TotalCount);
    }

    public async Task<JobDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var job = await jobs.GetByIdAsync(id, cancellationToken);
        return job is null ? null : ToDto(job);
    }

    public async Task<JobDto?> CancelAsync(Guid id, CancellationToken cancellationToken)
    {
        var job = await jobs.GetByIdAsync(id, cancellationToken);
        if (job is null) return null;
        var oldStatus = job.Status;
        try { job.Cancel(DateTime.UtcNow); }
        catch (InvalidOperationException exception)
        {
            throw new FileFlowException("invalid_job_transition", exception.Message, 409);
        }
        var now = job.UpdatedAtUtc;
        job.Logs.Add(new JobLogEntity(Guid.NewGuid(), job.Id, "Cancelled", oldStatus, job.Status,
            "Người dùng đã hủy công việc.", now));
        await jobs.SaveChangesAsync(cancellationToken);
        return ToDto(job);
    }

    public async Task<JobDto?> RetryAsync(Guid id, CancellationToken cancellationToken)
    {
        var job = await jobs.GetByIdAsync(id, cancellationToken);
        if (job is null) return null;
        var oldStatus = job.Status;
        try { job.Retry(DateTime.UtcNow); }
        catch (InvalidOperationException exception)
        {
            var code = job.Status == JobStatus.Failed && job.RetryCount >= job.MaxRetries
                ? "max_retries_exceeded" : "invalid_job_transition";
            throw new FileFlowException(code, exception.Message, 409);
        }
        var now = job.UpdatedAtUtc;
        job.Logs.Add(new JobLogEntity(Guid.NewGuid(), job.Id, "Retried", oldStatus, job.Status,
            $"Người dùng yêu cầu thử lại (lần {job.RetryCount}/{job.MaxRetries}).", now));
        var messageId = Guid.NewGuid();
        System.Text.Json.JsonElement? parameters = null;
        if (job.Parameters is not null)
        {
            using var document = System.Text.Json.JsonDocument.Parse(job.Parameters);
            parameters = document.RootElement.Clone();
        }
        var message = new FileProcessingMessage(1, messageId, job.Id, job.FileId, job.JobType,
            parameters, now, null);
        await jobs.AddOutboxAsync(new OutboxMessageEntity(Guid.NewGuid(), messageId, job.Id,
            nameof(FileProcessingMessage), serializer.Serialize(message), now), cancellationToken);
        await jobs.SaveChangesAsync(cancellationToken);
        return ToDto(job);
    }

    public async Task<JobLogPageDto?> GetLogsAsync(Guid id, int page, int pageSize, CancellationToken cancellationToken)
    {
        ValidatePagination(page, pageSize);
        if (!await jobs.ExistsAsync(id, cancellationToken)) return null;
        var result = await jobs.GetLogsAsync(id, (page - 1) * pageSize, pageSize, cancellationToken);
        return new JobLogPageDto(result.Items.Select(ToLog).ToArray(), page, pageSize, result.TotalCount);
    }

    private static void ValidatePagination(int page, int pageSize)
    {
        if (page < 1 || pageSize is < 1 or > 100 || (long)(page - 1) * pageSize > int.MaxValue)
            throw new FileFlowException("invalid_pagination", "page phải từ 1 và pageSize phải trong khoảng 1–100.", 400);
    }

    private static void ValidateEnum<T>(T? value, string name) where T : struct, Enum
    {
        if (value.HasValue && !Enum.IsDefined(value.Value))
            throw new FileFlowException("invalid_" + name, $"Giá trị {name} không hợp lệ.", 400);
    }

    private static JobDto ToDto(JobEntity job)
    {
        System.Text.Json.JsonElement? parameters = null;
        if (job.Parameters is not null)
        {
            using var document = System.Text.Json.JsonDocument.Parse(job.Parameters);
            parameters = document.RootElement.Clone();
        }
        return new JobDto(job.Id, job.FileId,
        job.File is null ? null : new JobFileDto(job.File.Id, job.File.OriginalFileName, job.File.Extension,
            job.File.ContentType, job.File.SizeBytes), job.JobType, job.Status, parameters, job.Priority,
        job.RetryCount, job.MaxRetries, job.ErrorCode, job.ErrorMessage, job.CreatedAtUtc, job.UpdatedAtUtc,
        job.StartedAtUtc, job.CompletedAtUtc, job.Logs.OrderBy(log => log.CreatedAtUtc).ThenBy(log => log.Id).Select(ToLog).ToArray());
    }

    private static JobListItemDto ToListItem(JobEntity job) => new(job.Id, job.FileId, job.File?.OriginalFileName,
        job.JobType, job.Status, job.Priority, job.RetryCount, job.MaxRetries, job.CreatedAtUtc, job.UpdatedAtUtc);

    private static JobLogDto ToLog(JobLogEntity log) => new(log.Id, log.EventType, log.OldStatus, log.NewStatus,
        log.Message, log.CreatedAtUtc);
}
