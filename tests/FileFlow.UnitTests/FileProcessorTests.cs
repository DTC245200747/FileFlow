using System.IO.Compression;
using FileFlow.Application.Interfaces;
using FileFlow.Application.Processing;
using FileFlow.Domain.Entities;
using ImageMagick;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FileFlow.UnitTests;

public sealed class FileProcessorTests
{
    [Fact]
    public async Task ImageConvert_ConvertsPngToWebPWithoutChangingInput()
    {
        var (context, storage) = CreateContext(JobType.ImageConvert, "{\"format\":\"webp\"}", ImageBytes(MagickFormat.Png));

        var result = await new ImageConvertProcessor().ProcessAsync(context, CancellationToken.None);

        using var converted = new MagickImage(result.Content);
        Assert.Equal(MagickFormat.WebP, converted.Format);
        Assert.Equal("sample.webp", result.FileName);
        Assert.Equal("image/webp", result.ContentType);
        Assert.Equal(MagickFormat.Png, new MagickImage(storage.InputBytes).Format);
    }

    [Fact]
    public async Task ImageConvert_RejectsUnsupportedTargetFormat()
    {
        var (context, _) = CreateContext(JobType.ImageConvert, "{\"format\":\"gif\"}", ImageBytes(MagickFormat.Png));
        await Assert.ThrowsAsync<FileProcessingException>(() => new ImageConvertProcessor().ProcessAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task ImageConvert_RejectsNonImageInput()
    {
        var (context, _) = CreateContext(JobType.ImageConvert, "{\"format\":\"png\"}", [1, 2, 3, 4]);
        await Assert.ThrowsAsync<FileProcessingException>(() => new ImageConvertProcessor().ProcessAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task Thumbnail_ResizesWithinRequestedBoundsAndPreservesAspectRatio()
    {
        var (context, _) = CreateContext(JobType.Thumbnail, "{\"width\":50,\"height\":50}", ImageBytes(MagickFormat.Png, 200, 100));

        var result = await new ThumbnailProcessor().ProcessAsync(context, CancellationToken.None);

        using var thumbnail = new MagickImage(result.Content);
        Assert.Equal(50UL, thumbnail.Width);
        Assert.Equal(25UL, thumbnail.Height);
        Assert.Equal("sample.thumb.png", result.FileName);
    }

    [Fact]
    public async Task Thumbnail_RejectsInvalidDimensions()
    {
        var (context, _) = CreateContext(JobType.Thumbnail, "{\"width\":0}", ImageBytes(MagickFormat.Png));
        await Assert.ThrowsAsync<FileProcessingException>(() => new ThumbnailProcessor().ProcessAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task ZipCompress_StoresFilesWithSafeBasenames()
    {
        var storage = new MemoryStorage();
        storage.Files["uploads/a.txt"] = [1, 2];
        storage.Files["uploads/b.txt"] = [3, 4];
        var files = new[]
        {
            new ProcessingFile(Guid.NewGuid(), "a.txt", "uploads/a.txt", "text/plain", 2),
            new ProcessingFile(Guid.NewGuid(), "b.txt", "uploads/b.txt", "text/plain", 2)
        };
        var context = new FileProcessingContext(Guid.NewGuid(), JobType.ZipCompress, null, files, storage);

        var result = await new ZipCompressProcessor().ProcessAsync(context, CancellationToken.None);

        using var archive = new ZipArchive(new MemoryStream(result.Content));
        Assert.Equal(new[] { "a.txt", "b.txt" }, archive.Entries.Select(entry => entry.FullName).ToArray());
        Assert.Equal("application/zip", result.ContentType);
    }

    [Fact]
    public async Task ZipCompress_MarksMissingFileIdAsFailed()
    {
        var missingId = Guid.NewGuid();
        var repository = new ProcessingRepository
        {
            ReturnAllFiles = false,
            Job = new ProcessingJob(Guid.NewGuid(), Guid.NewGuid(), JobType.ZipCompress, $"{{\"fileIds\":[\"{missingId}\"]}}")
        };
        var service = CreateService(repository, new MemoryStorage());
        await service.ProcessAsync(repository.Job.Id, CancellationToken.None);
        Assert.Equal("input_missing", repository.ErrorCode);
        Assert.Equal(1, repository.FailedCount);
    }

    [Fact]
    public async Task ProcessingService_SavesResultAndCompletesOnlyAfterOutputWasWritten()
    {
        var storage = new MemoryStorage();
        storage.Files["uploads/input.png"] = ImageBytes(MagickFormat.Png);
        var repository = new ProcessingRepository { Job = new ProcessingJob(Guid.NewGuid(), Guid.NewGuid(), JobType.Thumbnail, "{}") };

        await CreateService(repository, storage).ProcessAsync(repository.Job.Id, CancellationToken.None);

        Assert.True(repository.Completed);
        Assert.Contains(storage.Files.Keys, path => path.StartsWith($"results/{repository.Job.Id:N}/", StringComparison.Ordinal));
        Assert.Equal(1, repository.ResultCount);
        Assert.Equal(0, repository.FailedCount);
    }

    [Fact]
    public async Task ProcessingService_StorageReadFailureMarksJobFailed()
    {
        var storage = new MemoryStorage { ThrowOnRead = true };
        var repository = new ProcessingRepository();

        await CreateService(repository, storage).ProcessAsync(repository.Job.Id, CancellationToken.None);

        Assert.False(repository.Completed);
        Assert.Equal("storage_processing_error", repository.ErrorCode);
        Assert.Equal(1, repository.FailedCount);
    }

    [Fact]
    public async Task ProcessingService_StorageWriteFailureMarksJobFailed()
    {
        var storage = new MemoryStorage { ThrowOnWrite = true };
        storage.Files["uploads/input.png"] = ImageBytes(MagickFormat.Png);
        var repository = new ProcessingRepository();

        await CreateService(repository, storage).ProcessAsync(repository.Job.Id, CancellationToken.None);

        Assert.Equal("storage_processing_error", repository.ErrorCode);
        Assert.Equal(1, repository.FailedCount);
        Assert.False(repository.Completed);
    }

    [Fact]
    public async Task ProcessingService_DeletesOutputWhenAtomicCompletionRejectsDuplicate()
    {
        var storage = new MemoryStorage();
        storage.Files["uploads/input.png"] = ImageBytes(MagickFormat.Png);
        var repository = new ProcessingRepository { CompleteResult = false };

        await CreateService(repository, storage).ProcessAsync(repository.Job.Id, CancellationToken.None);

        Assert.DoesNotContain(storage.Files.Keys, path => path.StartsWith($"results/{repository.Job.Id:N}/", StringComparison.Ordinal));
        Assert.Equal(0, repository.ResultCount);
        Assert.False(repository.Completed);
    }

    [Fact]
    public async Task ProcessorFactory_RejectsUnsupportedJobType()
    {
        var factory = new FileProcessorFactory([new ImageConvertProcessor(), new ThumbnailProcessor(), new ZipCompressProcessor()]);
        Assert.Throws<UnsupportedJobTypeException>(() => factory.Get((JobType)999));
    }

    private static JobFileProcessingService CreateService(ProcessingRepository repository, MemoryStorage storage) => new(
        repository,
        new FileProcessorFactory([new ImageConvertProcessor(), new ThumbnailProcessor(), new ZipCompressProcessor()]),
        storage,
        NullLogger<JobFileProcessingService>.Instance);

    private static (FileProcessingContext Context, MemoryStorage Storage) CreateContext(JobType type, string? parameters, byte[] input)
    {
        var storage = new MemoryStorage();
        storage.Files["uploads/input"] = input;
        var file = new ProcessingFile(Guid.NewGuid(), "sample.png", "uploads/input", "image/png", input.Length);
        return (new FileProcessingContext(Guid.NewGuid(), type, parameters, [file], storage), storage);
    }

    private static byte[] ImageBytes(MagickFormat format, uint width = 100, uint height = 50)
    {
        using var image = new MagickImage(MagickColors.Red, width, height) { Format = format };
        using var output = new MemoryStream();
        image.Write(output);
        return output.ToArray();
    }

    private sealed class MemoryStorage : IFileStorage
    {
        public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);
        public bool ThrowOnRead { get; init; }
        public bool ThrowOnWrite { get; init; }
        public byte[] InputBytes => Files["uploads/input"];
        public async Task<string> SaveAsync(string relativePath, Stream content, CancellationToken cancellationToken)
        {
            if (ThrowOnWrite) throw new IOException("write failed");
            using var output = new MemoryStream();
            await content.CopyToAsync(output, cancellationToken);
            Files.Add(relativePath, output.ToArray());
            return "sha256";
        }
        public Task<Stream?> OpenReadAsync(string relativePath, CancellationToken cancellationToken)
        {
            if (ThrowOnRead) throw new IOException("read failed");
            return Task.FromResult<Stream?>(Files.TryGetValue(relativePath, out var bytes) ? new MemoryStream(bytes) : null);
        }
        public Task<string?> MoveToTrashAsync(string relativePath, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
        public Task RestoreFromTrashAsync(string relativePath, string trashPath, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task PurgeTrashAsync(string trashPath, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task DeleteAsync(string relativePath, CancellationToken cancellationToken) { Files.Remove(relativePath); return Task.CompletedTask; }
    }

    private sealed class ProcessingRepository : IFileProcessingRepository
    {
        private readonly ProcessingFile _file;
        public ProcessingJob Job { get; set; }
        public bool ReturnAllFiles { get; init; } = true;
        public bool Completed { get; private set; }
        public string? ErrorCode { get; private set; }
        public int ResultCount { get; private set; }
        public int FailedCount { get; private set; }
        public bool CompleteResult { get; init; } = true;
        public ProcessingRepository()
        {
            var fileId = Guid.NewGuid();
            Job = new ProcessingJob(Guid.NewGuid(), fileId, JobType.Thumbnail, "{}");
            _file = new ProcessingFile(fileId, "sample.png", "uploads/input.png", "image/png", 100);
        }
        public Task<ProcessingJob?> GetJobAsync(Guid jobId, CancellationToken cancellationToken) => Task.FromResult<ProcessingJob?>(Job);
        public Task<IReadOnlyList<ProcessingFile>> GetFilesAsync(IReadOnlyCollection<Guid> fileIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ProcessingFile>>(ReturnAllFiles ? [_file] : []);
        public Task<JobResultEntity?> GetResultAsync(Guid jobId, CancellationToken cancellationToken) => Task.FromResult<JobResultEntity?>(null);
        public Task<bool?> GetCompletionStateAsync(Guid jobId, CancellationToken cancellationToken) => Task.FromResult<bool?>(Completed);
        public Task<bool> CompleteAsync(Guid jobId, string fileName, string storagePath, string contentType, long sizeBytes, CancellationToken cancellationToken)
        {
            Assert.True(sizeBytes > 0);
            if (!CompleteResult) return Task.FromResult(false);
            Completed = true;
            ResultCount++;
            return Task.FromResult(true);
        }
        public Task<bool> FailAsync(Guid jobId, string errorCode, string errorMessage, CancellationToken cancellationToken)
        {
            ErrorCode = errorCode;
            FailedCount++;
            return Task.FromResult(true);
        }
    }
}
