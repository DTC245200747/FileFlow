using FileFlow.Domain.Entities;

namespace FileFlow.Application.Interfaces;

public interface IOutboxRepository
{
    Task<IReadOnlyList<OutboxMessageEntity>> ClaimBatchAsync(Guid leaseToken, DateTime nowUtc,
        DateTime leaseExpiresAtUtc, int batchSize, CancellationToken cancellationToken);
    Task<bool> MarkPublishedAsync(Guid outboxId, Guid leaseToken, DateTime processedAtUtc,
        CancellationToken cancellationToken);
    Task<bool> RecordFailureAsync(Guid outboxId, Guid leaseToken, string safeError, int maxRetries,
        DateTime failedAtUtc, DateTime nextAttemptAtUtc, CancellationToken cancellationToken);
}
