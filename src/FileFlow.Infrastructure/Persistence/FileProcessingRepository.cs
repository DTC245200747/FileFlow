using FileFlow.Application.Processing;
using FileFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FileFlow.Infrastructure.Persistence;

public sealed class FileProcessingRepository(FileFlowDbContext db) : IFileProcessingRepository
{
    public Task<ProcessingJob?> GetJobAsync(Guid jobId, CancellationToken cancellationToken) =>
        db.Jobs.AsNoTracking().Where(job => job.Id == jobId)
            .Select(job => new ProcessingJob(job.Id, job.FileId, job.JobType, job.Parameters))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<ProcessingFile>> GetFilesAsync(IReadOnlyCollection<Guid> fileIds, CancellationToken cancellationToken)
    {
        if (fileIds.Count == 0) return [];
        return await db.Files.AsNoTracking().Where(file => fileIds.Contains(file.Id) && !file.IsDeleted)
            .Select(file => new ProcessingFile(file.Id, file.OriginalFileName, file.StoragePath, file.ContentType, file.SizeBytes))
            .ToListAsync(cancellationToken);
    }

    public Task<JobResultEntity?> GetResultAsync(Guid jobId, CancellationToken cancellationToken) =>
        db.JobResults.AsNoTracking().Where(result => result.JobId == jobId)
            .OrderByDescending(result => result.CreatedAtUtc).FirstOrDefaultAsync(cancellationToken);

    public Task<bool?> GetCompletionStateAsync(Guid jobId, CancellationToken cancellationToken) =>
        db.Jobs.AsNoTracking().Where(job => job.Id == jobId)
            .Select(job => (bool?)(job.Status == JobStatus.Completed)).SingleOrDefaultAsync(cancellationToken);

    public async Task<bool> CompleteAsync(Guid jobId, string fileName, string storagePath, string contentType,
        long sizeBytes, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var updated = await db.Jobs.Where(job => job.Id == jobId && job.Status == JobStatus.Processing &&
                !db.JobResults.Any(result => result.JobId == jobId))
            .ExecuteUpdateAsync(update => update
                .SetProperty(job => job.Status, JobStatus.Completed)
                .SetProperty(job => job.CompletedAtUtc, (DateTime?)now)
                .SetProperty(job => job.UpdatedAtUtc, now), cancellationToken);
        if (updated == 0) return false;
        db.JobResults.Add(new JobResultEntity(Guid.NewGuid(), jobId, fileName, storagePath, contentType, sizeBytes, now));
        db.JobLogs.Add(new JobLogEntity(Guid.NewGuid(), jobId, "Completed", JobStatus.Processing, JobStatus.Completed,
            "Đã lưu tệp kết quả và hoàn tất xử lý.", now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> FailAsync(Guid jobId, string errorCode, string errorMessage, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var updated = await db.Jobs.Where(job => job.Id == jobId && job.Status == JobStatus.Processing)
            .ExecuteUpdateAsync(update => update
                .SetProperty(job => job.Status, JobStatus.Failed)
                .SetProperty(job => job.ErrorCode, errorCode.Length > 100 ? errorCode[..100] : errorCode)
                .SetProperty(job => job.ErrorMessage, errorMessage.Length > 2000 ? errorMessage[..2000] : errorMessage)
                .SetProperty(job => job.CompletedAtUtc, (DateTime?)now)
                .SetProperty(job => job.UpdatedAtUtc, now), cancellationToken);
        if (updated == 0) return false;
        db.JobLogs.Add(new JobLogEntity(Guid.NewGuid(), jobId, "Failed", JobStatus.Processing, JobStatus.Failed,
            "Xử lý thất bại: " + (errorCode.Length > 100 ? errorCode[..100] : errorCode), now));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
