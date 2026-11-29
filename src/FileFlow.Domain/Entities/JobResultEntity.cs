namespace FileFlow.Domain.Entities;

/// <summary>Kết quả đầu ra cho giai đoạn xử lý file trong tương lai; giai đoạn này chưa tạo bản ghi.</summary>
public sealed class JobResultEntity
{
    private JobResultEntity() { }

    public Guid Id { get; private set; }
    public Guid JobId { get; private set; }
    public JobEntity? Job { get; private set; }
    public string ResultFileName { get; private set; } = string.Empty;
    public string StoragePath { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public long SizeBytes { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
}
