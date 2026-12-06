namespace FileFlow.Domain.Entities;

public enum OutboxStatus
{
    Pending,
    Processing,
    Processed,
    Failed
}
