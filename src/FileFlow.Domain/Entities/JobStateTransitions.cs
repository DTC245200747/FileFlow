namespace FileFlow.Domain.Entities;

/// <summary>Quy tắc chuyển trạng thái tập trung để API không thể tự đặt trạng thái tùy ý.</summary>
public static class JobStateTransitions
{
    public static bool IsAllowed(JobStatus current, JobStatus next) =>
        (current, next) switch
        {
            (JobStatus.Pending, JobStatus.Cancelled) => true,
            (JobStatus.Pending, JobStatus.Queued) => true,
            (JobStatus.Queued, JobStatus.Processing) => true,
            (JobStatus.Processing, JobStatus.Completed) => true,
            (JobStatus.Processing, JobStatus.Failed) => true,
            (JobStatus.Failed, JobStatus.Pending) => true,
            _ => false
        };

    public static void EnsureAllowed(JobStatus current, JobStatus next)
    {
        if (!IsAllowed(current, next))
            throw new InvalidOperationException($"Không thể chuyển Job từ {current} sang {next}.");
    }
}
