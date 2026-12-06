namespace FileFlow.Domain.Entities;

/// <summary>Thông điệp được lưu cùng Job để publisher có thể gửi lại nếu broker tạm ngừng.</summary>
public sealed class OutboxMessageEntity
{
    private OutboxMessageEntity() { }

    public OutboxMessageEntity(Guid id, Guid messageId, Guid jobId, string messageType,
        string payload, DateTime createdAtUtc)
    {
        Id = id;
        MessageId = messageId;
        JobId = jobId;
        MessageType = messageType;
        Payload = payload;
        Status = OutboxStatus.Pending;
        CreatedAtUtc = DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc);
        AvailableAtUtc = CreatedAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid MessageId { get; private set; }
    public Guid JobId { get; private set; }
    public string MessageType { get; private set; } = string.Empty;
    public string Payload { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? ProcessedAtUtc { get; private set; }
    public DateTime? LastAttemptAtUtc { get; private set; }
    public DateTime AvailableAtUtc { get; private set; }
    public OutboxStatus Status { get; private set; }
    public int RetryCount { get; private set; }
    public string? ErrorMessage { get; private set; }
    public Guid? LockToken { get; private set; }
    public DateTime? LeaseExpiresAtUtc { get; private set; }

    public void MarkClaimed(Guid leaseToken, DateTime leaseExpiresAtUtc)
    {
        if (leaseToken == Guid.Empty) throw new ArgumentException("Lease token không hợp lệ.", nameof(leaseToken));
        if (Status is not (OutboxStatus.Pending or OutboxStatus.Processing))
            throw new InvalidOperationException("Outbox không ở trạng thái có thể claim.");
        Status = OutboxStatus.Processing;
        LockToken = leaseToken;
        LeaseExpiresAtUtc = DateTime.SpecifyKind(leaseExpiresAtUtc, DateTimeKind.Utc);
    }

    public void RecordFailure(string safeError, int maxRetries, DateTime failedAtUtc, DateTime availableAtUtc)
    {
        if (Status != OutboxStatus.Processing)
            throw new InvalidOperationException("Chỉ Outbox đang được xử lý mới ghi nhận lỗi gửi.");
        if (maxRetries < 1) throw new ArgumentOutOfRangeException(nameof(maxRetries));

        RetryCount++;
        LastAttemptAtUtc = DateTime.SpecifyKind(failedAtUtc, DateTimeKind.Utc);
        ErrorMessage = safeError.Length <= 500 ? safeError : safeError[..500];
        Status = RetryCount >= maxRetries ? OutboxStatus.Failed : OutboxStatus.Pending;
        AvailableAtUtc = DateTime.SpecifyKind(availableAtUtc, DateTimeKind.Utc);
        LockToken = null;
        LeaseExpiresAtUtc = null;
    }

    public void MarkProcessed(DateTime processedAtUtc)
    {
        if (Status != OutboxStatus.Processing)
            throw new InvalidOperationException("Chỉ Outbox đang được xử lý mới có thể hoàn tất.");
        Status = OutboxStatus.Processed;
        ProcessedAtUtc = DateTime.SpecifyKind(processedAtUtc, DateTimeKind.Utc);
        ErrorMessage = null;
        LockToken = null;
        LeaseExpiresAtUtc = null;
    }
}
