using FileFlow.Application.Interfaces;
using FileFlow.Application.Messaging;
using FileFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FileFlow.Infrastructure.Persistence;

/// <summary>Nhận Job bằng cập nhật có điều kiện để chỉ một delivery chuyển Queued sang Processing.</summary>
public sealed class JobMessageRepository(FileFlowDbContext dbContext) : IJobMessageRepository
{
    public async Task<JobMessageHandlingResult> TryStartProcessingAsync(
        FileProcessingMessage message,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var outbox = await dbContext.OutboxMessages.AsNoTracking()
            .Where(item => item.MessageId == message.MessageId)
            .Select(item => new { item.JobId, item.Status })
            .SingleOrDefaultAsync(cancellationToken);

        if (outbox is null || outbox.JobId != message.JobId)
            return JobMessageHandlingResult.Invalid;
        if (outbox.Status != OutboxStatus.Processed)
            return outbox.Status is OutboxStatus.Pending or OutboxStatus.Processing
                ? JobMessageHandlingResult.NotReady
                : JobMessageHandlingResult.Invalid;

        var job = await dbContext.Jobs.AsNoTracking()
            .Where(item => item.Id == message.JobId)
            .Select(item => new { item.FileId, item.JobType, item.Status })
            .SingleOrDefaultAsync(cancellationToken);

        if (job is null)
            return JobMessageHandlingResult.JobNotFound;
        if (job.FileId != message.FileId || job.JobType != message.JobType)
            return JobMessageHandlingResult.Invalid;

        var fileExists = await dbContext.Files.AnyAsync(file =>
            file.Id == message.FileId && !file.IsDeleted, cancellationToken);
        if (!fileExists)
            return JobMessageHandlingResult.FileNotFound;

        if (job.Status == JobStatus.Processing)
            return JobMessageHandlingResult.Started;
        if (job.Status != JobStatus.Queued)
            return job.Status == JobStatus.Pending
                ? JobMessageHandlingResult.NotReady
                : JobMessageHandlingResult.AlreadyHandled;

        JobStateTransitions.EnsureAllowed(JobStatus.Queued, JobStatus.Processing);
        var now = DateTime.UtcNow;
        var updated = await dbContext.Jobs
            .Where(item => item.Id == message.JobId && item.Status == JobStatus.Queued)
            .ExecuteUpdateAsync(updates => updates
                .SetProperty(item => item.Status, JobStatus.Processing)
                .SetProperty(item => item.StartedAtUtc, (DateTime?)now)
                .SetProperty(item => item.UpdatedAtUtc, now), cancellationToken);

        if (updated == 0)
        {
            var currentStatus = await dbContext.Jobs.AsNoTracking()
                .Where(item => item.Id == message.JobId)
                .Select(item => (JobStatus?)item.Status)
                .SingleOrDefaultAsync(cancellationToken);
            return currentStatus == JobStatus.Pending
                ? JobMessageHandlingResult.NotReady
                : JobMessageHandlingResult.AlreadyHandled;
        }

        dbContext.JobLogs.Add(new JobLogEntity(Guid.NewGuid(), message.JobId, "ProcessingStarted",
            JobStatus.Queued, JobStatus.Processing,
            "Worker đã nhận message và chuyển Job sang trạng thái Processing.", now));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return JobMessageHandlingResult.Started;
    }
}
