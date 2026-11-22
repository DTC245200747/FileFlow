namespace FileFlow.Domain.Entities;

/// <summary>Metadata của một tệp. Nội dung tệp được lưu trong storage, không lưu trong database.</summary>
public sealed class FileEntity
{
    private FileEntity() { }

    public FileEntity(
        Guid id,
        string originalFileName,
        string storedFileName,
        string extension,
        string contentType,
        long sizeBytes,
        string storagePath,
        string checksumSha256,
        DateTime createdAtUtc)
    {
        Id = id;
        OriginalFileName = originalFileName;
        StoredFileName = storedFileName;
        Extension = extension;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        StoragePath = storagePath;
        ChecksumSha256 = checksumSha256;
        CreatedAtUtc = DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc);
    }

    public Guid Id { get; private set; }
    public string OriginalFileName { get; private set; } = string.Empty;
    public string StoredFileName { get; private set; } = string.Empty;
    public string Extension { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public long SizeBytes { get; private set; }
    /// <summary>Đường dẫn tương đối từ storage root, ví dụ uploads/abc.pdf.</summary>
    public string StoragePath { get; private set; } = string.Empty;
    public string ChecksumSha256 { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }
    public bool IsDeleted { get; private set; }

    public void MarkDeleted(DateTime deletedAtUtc)
    {
        IsDeleted = true;
        UpdatedAtUtc = DateTime.SpecifyKind(deletedAtUtc, DateTimeKind.Utc);
    }

    public void UndoDelete()
    {
        IsDeleted = false;
        UpdatedAtUtc = null;
    }
}
