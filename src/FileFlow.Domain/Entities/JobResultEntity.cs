namespace FileFlow.Domain.Entities;

/// <summary>Kết quả đầu ra cho giai đoạn xử lý file trong tương lai; giai đoạn này chưa tạo bản ghi.</summary>
public sealed class JobResultEntity
{
    private JobResultEntity() { }

    public JobResultEntity(Guid id, Guid jobId, string resultFileName, string storagePath,
        string contentType, long sizeBytes, DateTime createdAtUtc)
    {
        if (id == Guid.Empty || jobId == Guid.Empty) throw new ArgumentException("JobResult identity không hợp lệ.");
        if (string.IsNullOrWhiteSpace(resultFileName) || resultFileName.Length > 255)
            throw new ArgumentException("Tên tệp kết quả không hợp lệ.", nameof(resultFileName));
        if (string.IsNullOrWhiteSpace(storagePath) || storagePath.Length > 512 || Path.IsPathRooted(storagePath) || storagePath.Contains("..", StringComparison.Ordinal))
            throw new ArgumentException("Đường dẫn storage không hợp lệ.", nameof(storagePath));
        if (string.IsNullOrWhiteSpace(contentType) || contentType.Length > 255 || sizeBytes < 0)
            throw new ArgumentException("Metadata tệp kết quả không hợp lệ.");
        Id = id;
        JobId = jobId;
        ResultFileName = resultFileName;
        StoragePath = storagePath;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        CreatedAtUtc = DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc);
    }

    public Guid Id { get; private set; }
    public Guid JobId { get; private set; }
    public JobEntity? Job { get; private set; }
    public string ResultFileName { get; private set; } = string.Empty;
    public string StoragePath { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public long SizeBytes { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
}
