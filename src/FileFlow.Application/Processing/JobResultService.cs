using FileFlow.Application.Interfaces;

namespace FileFlow.Application.Processing;

public sealed class JobResultService(IFileProcessingRepository repository, IFileStorage storage) : IJobResultService
{
    public async Task<JobResultDto?> GetAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var result = await repository.GetResultAsync(jobId, cancellationToken);
        return result is null ? null : new JobResultDto(result.Id, result.JobId, result.ResultFileName,
            result.ContentType, result.SizeBytes, result.CreatedAtUtc);
    }

    public async Task<FileResultDownload?> OpenDownloadAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var result = await repository.GetResultAsync(jobId, cancellationToken);
        if (result is null) return null;
        var stream = await storage.OpenReadAsync(result.StoragePath, cancellationToken);
        return stream is null ? null : new FileResultDownload(stream, result.ContentType, result.ResultFileName);
    }

    public Task<bool?> IsCompletedAsync(Guid jobId, CancellationToken cancellationToken) =>
        repository.GetCompletionStateAsync(jobId, cancellationToken);
}
