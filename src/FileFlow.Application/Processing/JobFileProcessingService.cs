using System.Text.Json;
using FileFlow.Application.Interfaces;
using FileFlow.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace FileFlow.Application.Processing;

public sealed class JobFileProcessingService(
    IFileProcessingRepository repository,
    IFileProcessorFactory processors,
    IFileStorage storage,
    ILogger<JobFileProcessingService> logger)
{
    public async Task ProcessAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await repository.GetJobAsync(jobId, cancellationToken)
            ?? throw new FileProcessingException("job_not_found", "Không tìm thấy Job cần xử lý.");
        string? outputPath = null;
        try
        {
            var inputIds = job.JobType == JobType.ZipCompress ? ParseFileIds(job.Parameters) : [job.FileId];
            if (inputIds.Count != inputIds.Distinct().Count())
                throw new FileProcessingException("invalid_file_ids", "fileIds không được chứa ID trùng lặp.");
            var files = await repository.GetFilesAsync(inputIds, cancellationToken);
            if (files.Count != inputIds.Count)
                throw new FileProcessingException("input_missing", "Một hoặc nhiều FileId không tồn tại hoặc đã bị xóa.");
            if (job.JobType != JobType.ZipCompress && files[0].SizeBytes is < 1 or > 20 * 1024 * 1024)
                throw new FileProcessingException("input_size_invalid", "Ảnh đầu vào phải nằm trong giới hạn 1 byte đến 20 MiB.");
            var processor = processors.Get(job.JobType);
            var processed = await processor.ProcessAsync(
                new FileProcessingContext(job.Id, job.JobType, job.Parameters, files, storage), cancellationToken);
            if (processed.Content.Length == 0 || processed.Content.Length > 100 * 1024 * 1024)
                throw new FileProcessingException("output_size_invalid", "Tệp kết quả rỗng hoặc vượt giới hạn 100 MiB.");
            var safeName = Path.GetFileName(processed.FileName);
            if (string.IsNullOrWhiteSpace(safeName) || safeName != processed.FileName || safeName.Contains("..", StringComparison.Ordinal))
                throw new FileProcessingException("invalid_output_name", "Tên tệp kết quả không hợp lệ.");
            outputPath = $"results/{job.Id:N}/{Guid.NewGuid():N}{Path.GetExtension(safeName).ToLowerInvariant()}";
            await using var stream = new MemoryStream(processed.Content, writable: false);
            await storage.SaveAsync(outputPath, stream, cancellationToken);
            var saved = await repository.CompleteAsync(job.Id, safeName, outputPath, processed.ContentType,
                processed.Content.LongLength, cancellationToken);
            if (!saved)
                await storage.DeleteAsync(outputPath, CancellationToken.None);
        }
        catch (FileProcessingException exception)
        {
            await repository.FailAsync(job.Id, exception.Code, exception.Message, cancellationToken);
            await CleanupAsync(outputPath, job.Id);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            await repository.FailAsync(job.Id, "storage_processing_error", "Không thể đọc hoặc ghi tệp trong Storage.", cancellationToken);
            logger.LogError("Lỗi Storage khi xử lý Job {JobId}; ErrorType={ErrorType}.", job.Id, exception.GetType().Name);
            await CleanupAsync(outputPath, job.Id);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await CleanupAsync(outputPath, job.Id);
            throw;
        }
        catch (Exception exception)
        {
            await CleanupAsync(outputPath, job.Id);
            await repository.FailAsync(job.Id, "processing_error", "Đã xảy ra lỗi khi xử lý tệp.", cancellationToken);
            logger.LogError("Lỗi xử lý Job {JobId}; ErrorType={ErrorType}.", job.Id, exception.GetType().Name);
        }
    }

    private static IReadOnlyList<Guid> ParseFileIds(string? parameters)
    {
        if (parameters is null)
            throw new FileProcessingException("invalid_file_ids", "ZipCompress yêu cầu Parameters.fileIds.");
        try
        {
            using var document = JsonDocument.Parse(parameters);
            if (!document.RootElement.TryGetProperty("fileIds", out var ids) || ids.ValueKind != JsonValueKind.Array)
                throw new FileProcessingException("invalid_file_ids", "Parameters.fileIds phải là mảng Guid.");
            var result = new List<Guid>();
            foreach (var item in ids.EnumerateArray())
                if (item.ValueKind != JsonValueKind.String || !Guid.TryParse(item.GetString(), out var id) || id == Guid.Empty)
                    throw new FileProcessingException("invalid_file_ids", "Parameters.fileIds chứa Guid không hợp lệ.");
                else result.Add(id);
            if (result.Count is < 1 or > 100)
                throw new FileProcessingException("invalid_file_ids", "ZipCompress yêu cầu từ 1 đến 100 FileId.");
            return result;
        }
        catch (JsonException) { throw new FileProcessingException("invalid_parameters", "Parameters không phải JSON hợp lệ."); }
    }

    private async Task CleanupAsync(string? outputPath, Guid jobId)
    {
        if (outputPath is null) return;
        try { await storage.DeleteAsync(outputPath, CancellationToken.None); }
        catch (Exception exception)
        {
            logger.LogError("Không thể dọn tệp đầu ra tạm cho Job {JobId}; ErrorType={ErrorType}.",
                jobId, exception.GetType().Name);
        }
    }
}
