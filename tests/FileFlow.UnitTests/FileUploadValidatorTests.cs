using FileFlow.Application.Services;
using FileFlow.Infrastructure.Storage;
using System.Security.Cryptography;
using Xunit;

namespace FileFlow.UnitTests;

public sealed class FileUploadValidatorTests
{
    private readonly FileUploadValidator _validator = new(new FileUploadOptions
    {
        MaxFileSizeBytes = 10,
        AllowedContentTypesByExtension = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            [".txt"] = ["text/plain"],
            [".pdf"] = ["application/pdf"]
        }
    });

    [Fact]
    public void Validate_AcceptsAllowedExtensionMimeAndSize()
    {
        var result = _validator.Validate("notes.txt", "text/plain", 10);

        Assert.Equal(FileUploadValidationError.None, result);
    }

    [Fact]
    public void Validate_RejectsEmptyFile()
    {
        var result = _validator.Validate("notes.txt", "text/plain", 0);

        Assert.Equal(FileUploadValidationError.Empty, result);
    }

    [Fact]
    public void Validate_RejectsMissingFileName()
    {
        var result = _validator.Validate(" ", "text/plain", 1);

        Assert.Equal(FileUploadValidationError.InvalidFileName, result);
    }

    [Fact]
    public void Validate_RejectsFileLargerThanConfiguredLimit()
    {
        var result = _validator.Validate("notes.txt", "text/plain", 11);

        Assert.Equal(FileUploadValidationError.TooLarge, result);
    }

    [Fact]
    public void Validate_RejectsUnsupportedExtension()
    {
        var result = _validator.Validate("script.exe", "application/octet-stream", 1);

        Assert.Equal(FileUploadValidationError.UnsupportedExtension, result);
    }

    [Fact]
    public void Validate_RejectsMimeTypeThatDoesNotMatchExtension()
    {
        var result = _validator.Validate("document.pdf", "text/plain", 1);

        Assert.Equal(FileUploadValidationError.UnsupportedContentType, result);
    }

    [Fact]
    public void StoredFileNameGenerator_UsesRandomGuidAndPreservesOnlyExtension()
    {
        var first = StoredFileNameGenerator.Create(".PDF");
        var second = StoredFileNameGenerator.Create(".pdf");

        Assert.EndsWith(".pdf", first);
        Assert.Matches("^[0-9a-f]{32}\\.pdf$", first);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public async Task PhysicalStorage_RejectsPathTraversal()
    {
        var root = Path.Combine(Path.GetTempPath(), "FileFlowTests", Guid.NewGuid().ToString("N"));
        var storage = new PhysicalFileStorage(root);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => storage.OpenReadAsync("../outside.txt", CancellationToken.None));

        Directory.Delete(root, recursive: true);
    }

    [Fact]
    public async Task PhysicalStorage_ReturnsNullWhenFileIsMissing()
    {
        var root = Path.Combine(Path.GetTempPath(), "FileFlowTests", Guid.NewGuid().ToString("N"));
        var storage = new PhysicalFileStorage(root);

        var stream = await storage.OpenReadAsync("uploads/missing.pdf", CancellationToken.None);

        Assert.Null(stream);
        Directory.Delete(root, recursive: true);
    }

    [Fact]
    public async Task PhysicalStorage_SavesContentAndReturnsSha256()
    {
        var root = Path.Combine(Path.GetTempPath(), "FileFlowTests", Guid.NewGuid().ToString("N"));
        var storage = new PhysicalFileStorage(root);
        var content = "small test file"u8.ToArray();
        await using var input = new MemoryStream(content);

        var checksum = await storage.SaveAsync("uploads/test.txt", input, CancellationToken.None);
        var storedContent = await File.ReadAllBytesAsync(Path.Combine(root, "uploads", "test.txt"));

        Assert.Equal(Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant(), checksum);
        Assert.Equal(content, storedContent);
        Directory.Delete(root, recursive: true);
    }
}
