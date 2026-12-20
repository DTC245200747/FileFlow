using FileFlow.Domain.Entities;
using FileFlow.Application.Interfaces;

namespace FileFlow.Application.Processing;

public sealed record ProcessingFile(Guid Id, string OriginalFileName, string StoragePath, string ContentType, long SizeBytes);
public sealed record ProcessingJob(Guid Id, Guid FileId, JobType JobType, string? Parameters);

public sealed record FileProcessingContext(
    Guid JobId,
    JobType JobType,
    string? Parameters,
    IReadOnlyList<ProcessingFile> Files,
    IFileStorage Storage);

public sealed record ProcessedFile(byte[] Content, string FileName, string ContentType);

public interface IFileProcessor
{
    JobType JobType { get; }
    Task<ProcessedFile> ProcessAsync(FileProcessingContext context, CancellationToken cancellationToken);
}

public interface IFileProcessorFactory
{
    IFileProcessor Get(JobType jobType);
}

public sealed class FileProcessorFactory(IEnumerable<IFileProcessor> processors) : IFileProcessorFactory
{
    private readonly IReadOnlyDictionary<JobType, IFileProcessor> _processors = processors.ToDictionary(processor => processor.JobType);

    public IFileProcessor Get(JobType jobType) => _processors.TryGetValue(jobType, out var processor)
        ? processor
        : throw new UnsupportedJobTypeException(jobType);
}

public sealed class UnsupportedJobTypeException(JobType jobType)
    : Exception($"JobType '{jobType}' không được hỗ trợ.");

public sealed class FileProcessingException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public interface IFileProcessingRepository
{
    Task<ProcessingJob?> GetJobAsync(Guid jobId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ProcessingFile>> GetFilesAsync(IReadOnlyCollection<Guid> fileIds, CancellationToken cancellationToken);
    Task<JobResultEntity?> GetResultAsync(Guid jobId, CancellationToken cancellationToken);
    Task<bool?> GetCompletionStateAsync(Guid jobId, CancellationToken cancellationToken);
    Task<bool> CompleteAsync(Guid jobId, string fileName, string storagePath, string contentType, long sizeBytes,
        CancellationToken cancellationToken);
    Task<bool> FailAsync(Guid jobId, string errorCode, string errorMessage, CancellationToken cancellationToken);
}

public sealed record JobResultDto(Guid Id, Guid JobId, string FileName, string ContentType, long SizeBytes, DateTime CreatedAtUtc);

public sealed record FileResultDownload(Stream Content, string ContentType, string FileName);

public interface IJobResultService
{
    Task<JobResultDto?> GetAsync(Guid jobId, CancellationToken cancellationToken);
    Task<FileResultDownload?> OpenDownloadAsync(Guid jobId, CancellationToken cancellationToken);
    Task<bool?> IsCompletedAsync(Guid jobId, CancellationToken cancellationToken);
}
