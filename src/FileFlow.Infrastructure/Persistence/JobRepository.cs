using FileFlow.Application.Interfaces;
using FileFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FileFlow.Infrastructure.Persistence;

public sealed class JobRepository(FileFlowDbContext dbContext) : IJobRepository
{
    public async Task AddAsync(JobEntity job, OutboxMessageEntity outboxMessage, CancellationToken cancellationToken)
    {
        await dbContext.Jobs.AddAsync(job, cancellationToken);
        await dbContext.OutboxMessages.AddAsync(outboxMessage, cancellationToken);
    }

    public Task AddOutboxAsync(OutboxMessageEntity outboxMessage, CancellationToken cancellationToken) =>
        dbContext.OutboxMessages.AddAsync(outboxMessage, cancellationToken).AsTask();

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);

    public async Task<(IReadOnlyList<JobEntity> Items, long TotalCount)> GetPageAsync(int skip, int pageSize,
        JobStatus? status, JobType? jobType, Guid? fileId, string? search, bool newestFirst,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Jobs.AsNoTracking().Include(job => job.File).AsQueryable();
        if (status.HasValue) query = query.Where(job => job.Status == status.Value);
        if (jobType.HasValue) query = query.Where(job => job.JobType == jobType.Value);
        if (fileId.HasValue) query = query.Where(job => job.FileId == fileId.Value);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(job => job.File != null && job.File.OriginalFileName.ToLower().Contains(term));
        }

        var totalCount = await query.LongCountAsync(cancellationToken);
        var ordered = newestFirst ? query.OrderByDescending(job => job.CreatedAtUtc) : query.OrderBy(job => job.CreatedAtUtc);
        var items = await ordered.ThenBy(job => job.Id).Skip(skip).Take(pageSize).ToListAsync(cancellationToken);
        return (items, totalCount);
    }

    public Task<JobEntity?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Jobs.Include(job => job.File).Include(job => job.Logs)
            .FirstOrDefaultAsync(job => job.Id == id, cancellationToken);

    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Jobs.AnyAsync(job => job.Id == id, cancellationToken);

    public async Task<(IReadOnlyList<JobLogEntity> Items, long TotalCount)> GetLogsAsync(Guid id, int skip,
        int pageSize, CancellationToken cancellationToken)
    {
        var query = dbContext.JobLogs.AsNoTracking().Where(log => log.JobId == id);
        var totalCount = await query.LongCountAsync(cancellationToken);
        var items = await query.OrderBy(log => log.CreatedAtUtc).ThenBy(log => log.Id)
            .Skip(skip).Take(pageSize).ToListAsync(cancellationToken);
        return (items, totalCount);
    }
}
