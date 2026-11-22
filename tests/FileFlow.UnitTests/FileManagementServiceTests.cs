using FileFlow.Application.DTOs;
using FileFlow.Application.Interfaces;
using FileFlow.Application.Services;
using FileFlow.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FileFlow.UnitTests;

public sealed class FileManagementServiceTests
{
    [Fact]
    public async Task Upload_SavesFileUnderGeneratedRelativePathAndPersistsMetadata()
    {
        var repository = new TestFileRepository();
        var storage = new TestFileStorage();
        var service = CreateService(repository, storage);
        await using var content = new MemoryStream("data"u8.ToArray());

        var metadata = await service.UploadAsync("report.pdf", "application/pdf", 4, content, CancellationToken.None);

        Assert.NotNull(repository.File);
        Assert.Equal(metadata.Id, repository.File.Id);
        Assert.Equal(new string('a', 64), repository.File.ChecksumSha256);
        Assert.Matches("^uploads/[0-9a-f]{32}\\.pdf$", repository.File.StoragePath);
    }

    [Fact]
    public async Task Upload_WhenDatabaseSaveFails_DeletesTheNewPhysicalFile()
    {
        var repository = new TestFileRepository { FailOnSave = true };
        var storage = new TestFileStorage();
        var service = CreateService(repository, storage);
        await using var content = new MemoryStream("data"u8.ToArray());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UploadAsync("report.pdf", "application/pdf", 4, content, CancellationToken.None));

        Assert.Matches("^uploads/[0-9a-f]{32}\\.pdf$", storage.DeletedPath);
    }

    [Fact]
    public async Task Delete_WhenDatabaseSaveFails_RestoresFileFromTemporaryArea()
    {
        var file = new FileEntity(Guid.NewGuid(), "report.pdf", "stored.pdf", ".pdf", "application/pdf", 4,
            "uploads/stored.pdf", new string('a', 64), DateTime.UtcNow);
        var repository = new TestFileRepository { File = file, FailOnSave = true };
        var storage = new TestFileStorage();
        var service = CreateService(repository, storage);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteAsync(file.Id, CancellationToken.None));

        Assert.Equal(("uploads/stored.pdf", "uploads/.trash/pending"), storage.RestoredPaths);
        Assert.False(file.IsDeleted);
    }

    [Fact]
    public async Task Delete_WhenDatabaseSaveSucceeds_SoftDeletesAndPurgesTemporaryFile()
    {
        var file = new FileEntity(Guid.NewGuid(), "report.pdf", "stored.pdf", ".pdf", "application/pdf", 4,
            "uploads/stored.pdf", new string('a', 64), DateTime.UtcNow);
        var repository = new TestFileRepository { File = file };
        var storage = new TestFileStorage();
        var service = CreateService(repository, storage);

        var deleted = await service.DeleteAsync(file.Id, CancellationToken.None);

        Assert.True(deleted);
        Assert.True(file.IsDeleted);
        Assert.Equal("uploads/.trash/pending", storage.PurgedPath);
    }

    private static FileManagementService CreateService(TestFileRepository repository, TestFileStorage storage) =>
        new(repository, storage, Options.Create(new FileUploadOptions()), NullLogger<FileManagementService>.Instance);

    private sealed class TestFileRepository : IFileRepository
    {
        public FileEntity? File { get; set; }
        public bool FailOnSave { get; init; }

        public Task AddAsync(FileEntity file, CancellationToken cancellationToken)
        {
            File = file;
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => FailOnSave
            ? Task.FromException(new InvalidOperationException("Simulated database failure"))
            : Task.CompletedTask;

        public Task<FileEntity?> GetByIdAsync(Guid id, bool includeDeleted, bool tracking, CancellationToken cancellationToken) =>
            Task.FromResult(File?.Id == id && (includeDeleted || !File.IsDeleted) ? File : null);

        public Task<(IReadOnlyList<FileEntity> Items, long TotalCount)> GetPageAsync(
            int skip, int pageSize, string? search, bool newestFirst, CancellationToken cancellationToken) =>
            Task.FromResult<(IReadOnlyList<FileEntity>, long)>(([], 0));
    }

    private sealed class TestFileStorage : IFileStorage
    {
        public string? DeletedPath { get; private set; }
        public (string Original, string Trash)? RestoredPaths { get; private set; }
        public string? PurgedPath { get; private set; }

        public Task<string> SaveAsync(string relativePath, Stream content, CancellationToken cancellationToken) =>
            Task.FromResult(new string('a', 64));

        public Task<Stream?> OpenReadAsync(string relativePath, CancellationToken cancellationToken) =>
            Task.FromResult<Stream?>(null);

        public Task<string?> MoveToTrashAsync(string relativePath, CancellationToken cancellationToken) =>
            Task.FromResult<string?>("uploads/.trash/pending");

        public Task RestoreFromTrashAsync(string relativePath, string trashPath, CancellationToken cancellationToken)
        {
            RestoredPaths = (relativePath, trashPath);
            return Task.CompletedTask;
        }

        public Task PurgeTrashAsync(string trashPath, CancellationToken cancellationToken)
        {
            PurgedPath = trashPath;
            return Task.CompletedTask;
        }

        public Task DeleteAsync(string relativePath, CancellationToken cancellationToken)
        {
            DeletedPath = relativePath;
            return Task.CompletedTask;
        }
    }
}
