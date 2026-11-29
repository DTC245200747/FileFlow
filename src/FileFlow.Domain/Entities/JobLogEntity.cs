namespace FileFlow.Domain.Entities;

public sealed class JobLogEntity
{
    private JobLogEntity() { }

    public JobLogEntity(Guid id, Guid jobId, string eventType, JobStatus? oldStatus,
        JobStatus? newStatus, string message, DateTime createdAtUtc)
    {
        Id = id;
        JobId = jobId;
        EventType = eventType;
        OldStatus = oldStatus;
        NewStatus = newStatus;
        Message = message;
        CreatedAtUtc = DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc);
    }

    public Guid Id { get; private set; }
    public Guid JobId { get; private set; }
    public JobEntity? Job { get; private set; }
    public string EventType { get; private set; } = string.Empty;
    public JobStatus? OldStatus { get; private set; }
    public JobStatus? NewStatus { get; private set; }
    public string Message { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }
}
