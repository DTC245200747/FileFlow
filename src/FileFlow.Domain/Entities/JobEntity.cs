namespace FileFlow.Domain.Entities;

public sealed class JobEntity
{
    private JobEntity() { }

    public JobEntity(Guid id, Guid fileId, JobType jobType, string? parameters, int priority,
        int maxRetries, DateTime createdAtUtc)
    {
        if (id == Guid.Empty) throw new ArgumentException("Job ID không hợp lệ.", nameof(id));
        if (fileId == Guid.Empty) throw new ArgumentException("File ID không hợp lệ.", nameof(fileId));
        if (!Enum.IsDefined(jobType)) throw new ArgumentOutOfRangeException(nameof(jobType));
        if (maxRetries < 0) throw new ArgumentOutOfRangeException(nameof(maxRetries));

        Id = id;
        FileId = fileId;
        JobType = jobType;
        Status = JobStatus.Pending;
        Parameters = parameters;
        Priority = priority;
        RetryCount = 0;
        MaxRetries = maxRetries;
        CreatedAtUtc = DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc);
        UpdatedAtUtc = CreatedAtUtc;
        Logs = [];
        Results = [];
    }

    public Guid Id { get; private set; }
    public Guid FileId { get; private set; }
    public FileEntity? File { get; private set; }
    public JobType JobType { get; private set; }
    public JobStatus Status { get; private set; }
    /// <summary>JSON đã được kiểm tra ở Application; PostgreSQL lưu dưới dạng jsonb.</summary>
    public string? Parameters { get; private set; }
    public int Priority { get; private set; }
    public int RetryCount { get; private set; }
    public int MaxRetries { get; private set; }
    public string? ErrorCode { get; private set; }
    public string? ErrorMessage { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime? StartedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public ICollection<JobLogEntity> Logs { get; private set; } = [];
    public ICollection<JobResultEntity> Results { get; private set; } = [];

    public void Cancel(DateTime occurredAtUtc)
    {
        JobStateTransitions.EnsureAllowed(Status, JobStatus.Cancelled);
        Status = JobStatus.Cancelled;
        UpdatedAtUtc = DateTime.SpecifyKind(occurredAtUtc, DateTimeKind.Utc);
    }

    /// <summary>Chỉ gọi sau khi RabbitMQ xác nhận publisher message.</summary>
    public void MarkQueued(DateTime queuedAtUtc)
    {
        JobStateTransitions.EnsureAllowed(Status, JobStatus.Queued);
        Status = JobStatus.Queued;
        UpdatedAtUtc = DateTime.SpecifyKind(queuedAtUtc, DateTimeKind.Utc);
    }

    public void Retry(DateTime occurredAtUtc)
    {
        JobStateTransitions.EnsureAllowed(Status, JobStatus.Pending);
        if (RetryCount >= MaxRetries)
            throw new InvalidOperationException("Job đã vượt quá số lần thử lại tối đa.");

        RetryCount++;
        Status = JobStatus.Pending;
        ErrorCode = null;
        ErrorMessage = null;
        StartedAtUtc = null;
        CompletedAtUtc = null;
        UpdatedAtUtc = DateTime.SpecifyKind(occurredAtUtc, DateTimeKind.Utc);
    }

    public void Complete(DateTime occurredAtUtc)
    {
        JobStateTransitions.EnsureAllowed(Status, JobStatus.Completed);
        Status = JobStatus.Completed;
        CompletedAtUtc = DateTime.SpecifyKind(occurredAtUtc, DateTimeKind.Utc);
        UpdatedAtUtc = CompletedAtUtc.Value;
    }

    public void Fail(string errorCode, string errorMessage, DateTime occurredAtUtc)
    {
        JobStateTransitions.EnsureAllowed(Status, JobStatus.Failed);
        Status = JobStatus.Failed;
        ErrorCode = errorCode.Length > 100 ? errorCode[..100] : errorCode;
        ErrorMessage = errorMessage.Length > 2000 ? errorMessage[..2000] : errorMessage;
        CompletedAtUtc = DateTime.SpecifyKind(occurredAtUtc, DateTimeKind.Utc);
        UpdatedAtUtc = CompletedAtUtc.Value;
    }
}
