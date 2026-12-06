using FileFlow.Application.Interfaces;
using FileFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FileFlow.Infrastructure.Persistence;

public sealed class OutboxRepository(FileFlowDbContext dbContext) : IOutboxRepository
{
    public async Task<IReadOnlyList<OutboxMessageEntity>> ClaimBatchAsync(Guid leaseToken, DateTime nowUtc,
        DateTime leaseExpiresAtUtc, int batchSize, CancellationToken cancellationToken)
    {
        // SKIP LOCKED cho phép nhiều publisher cùng chạy mà mỗi bản ghi chỉ được một lease xử lý.
        var claimed = await dbContext.OutboxMessages.FromSqlInterpolated($"""
            UPDATE "OutboxMessages" AS message
            SET "Status" = 'Processing',
                "LockToken" = {leaseToken},
                "LeaseExpiresAtUtc" = {leaseExpiresAtUtc}
            WHERE message."Id" IN (
                SELECT candidate."Id"
                FROM "OutboxMessages" AS candidate
                WHERE (candidate."Status" = 'Pending' AND candidate."AvailableAtUtc" <= {nowUtc})
                   OR (candidate."Status" = 'Processing' AND candidate."LeaseExpiresAtUtc" <= {nowUtc})
                ORDER BY candidate."CreatedAtUtc", candidate."Id"
                LIMIT {batchSize}
                FOR UPDATE SKIP LOCKED
            )
            RETURNING message.*
            """).AsNoTracking().ToListAsync(cancellationToken);

        return claimed;
    }

    public async Task<bool> MarkPublishedAsync(Guid outboxId, Guid leaseToken, DateTime processedAtUtc,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var claimed = await GetLockedMessageAsync(outboxId, leaseToken, cancellationToken);
        if (claimed is null) return false;

        var job = await dbContext.Jobs.Include(item => item.Logs)
            .FirstOrDefaultAsync(item => item.Id == claimed.JobId, cancellationToken);
        if (job is null)
            throw new InvalidOperationException($"Không tìm thấy Job {claimed.JobId} của Outbox {outboxId}.");

        var affected = await dbContext.OutboxMessages.Where(item => item.Id == outboxId &&
                item.Status == OutboxStatus.Processing && item.LockToken == leaseToken)
            .ExecuteUpdateAsync(updates => updates
                .SetProperty(item => item.Status, OutboxStatus.Processed)
                .SetProperty(item => item.ProcessedAtUtc, (DateTime?)processedAtUtc)
                .SetProperty(item => item.ErrorMessage, (string?)null)
                .SetProperty(item => item.LockToken, (Guid?)null)
                .SetProperty(item => item.LeaseExpiresAtUtc, (DateTime?)null), cancellationToken);
        if (affected != 1) return false;

        if (job.Status == JobStatus.Pending)
        {
            var oldStatus = job.Status;
            job.MarkQueued(processedAtUtc);
            job.Logs.Add(new JobLogEntity(Guid.NewGuid(), job.Id, "Queued", oldStatus, JobStatus.Queued,
                "RabbitMQ đã xác nhận nhận công việc.", processedAtUtc));
        }
        else if (job.Status == JobStatus.Cancelled)
        {
            // Cancel có thể đến đúng lúc message đang publish; Worker sau này phải bỏ qua Job đã hủy.
            job.Logs.Add(new JobLogEntity(Guid.NewGuid(), job.Id, "PublishConfirmedAfterCancel",
                JobStatus.Cancelled, JobStatus.Cancelled,
                "RabbitMQ xác nhận message sau khi Job đã bị hủy.", processedAtUtc));
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> RecordFailureAsync(Guid outboxId, Guid leaseToken, string safeError, int maxRetries,
        DateTime failedAtUtc, DateTime nextAttemptAtUtc, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var message = await GetLockedMessageAsync(outboxId, leaseToken, cancellationToken);
        if (message is null) return false;
        message.RecordFailure(safeError, maxRetries, failedAtUtc, nextAttemptAtUtc);
        dbContext.Attach(message);
        dbContext.Entry(message).Property(item => item.Status).IsModified = true;
        dbContext.Entry(message).Property(item => item.RetryCount).IsModified = true;
        dbContext.Entry(message).Property(item => item.ErrorMessage).IsModified = true;
        dbContext.Entry(message).Property(item => item.AvailableAtUtc).IsModified = true;
        dbContext.Entry(message).Property(item => item.LastAttemptAtUtc).IsModified = true;
        dbContext.Entry(message).Property(item => item.LockToken).IsModified = true;
        dbContext.Entry(message).Property(item => item.LeaseExpiresAtUtc).IsModified = true;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task<OutboxMessageEntity?> GetLockedMessageAsync(Guid id, Guid leaseToken,
        CancellationToken cancellationToken)
    {
        var rows = await dbContext.OutboxMessages.FromSqlInterpolated($"""
            SELECT * FROM "OutboxMessages"
            WHERE "Id" = {id} AND "Status" = 'Processing' AND "LockToken" = {leaseToken}
            FOR UPDATE
            """).AsNoTracking().ToListAsync(cancellationToken);
        return rows.SingleOrDefault();
    }
}
