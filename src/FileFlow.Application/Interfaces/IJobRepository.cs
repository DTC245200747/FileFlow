using FileFlow.Domain.Entities;

namespace FileFlow.Application.Interfaces;

public interface IJobRepository
{
    Task AddAsync(JobEntity job, OutboxMessageEntity outboxMessage, CancellationToken cancellationToken);
    Task AddOutboxAsync(OutboxMessageEntity outboxMessage, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
    Task<(IReadOnlyList<JobEntity> Items, long TotalCount)> GetPageAsync(int skip, int pageSize,
        JobStatus? status, JobType? jobType, Guid? fileId, string? search, bool newestFirst,
        CancellationToken cancellationToken);
    Task<JobEntity?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken);
    Task<(IReadOnlyList<JobLogEntity> Items, long TotalCount)> GetLogsAsync(Guid id, int skip, int pageSize,
        CancellationToken cancellationToken);
}
