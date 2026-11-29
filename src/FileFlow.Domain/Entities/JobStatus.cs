namespace FileFlow.Domain.Entities;

public enum JobStatus
{
    Pending,
    Queued,
    Processing,
    Completed,
    Failed,
    Cancelled
}
