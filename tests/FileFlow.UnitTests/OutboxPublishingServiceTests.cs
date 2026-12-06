using System.Text.Json;
using FileFlow.Application.Interfaces;
using FileFlow.Application.Messaging;
using FileFlow.Application.Services;
using FileFlow.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FileFlow.UnitTests;

public sealed class OutboxPublishingServiceTests
{
    [Fact]
    public void Serializer_RoundTripsVersionedFileProcessingMessage()
    {
        var serializer = new SystemTextJsonMessageSerializer();
        using var document = JsonDocument.Parse("{\"width\":320}");
        var message = new FileProcessingMessage(1, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            JobType.Thumbnail, document.RootElement.Clone(), DateTime.UtcNow, "trace-123");

        var payload = serializer.Serialize(message);
        var result = serializer.Deserialize<FileProcessingMessage>(payload);

        Assert.Equal(message.MessageId, result.MessageId);
        Assert.Equal(message.JobId, result.JobId);
        Assert.Equal(JobType.Thumbnail, result.JobType);
        Assert.Equal(320, result.Parameters?.GetProperty("width").GetInt32());
        Assert.Equal("trace-123", result.CorrelationId);
    }

    [Fact]
    public async Task PublishBatchAsync_MarksJobQueuedOnlyAfterPublisherConfirm()
    {
        var fixture = CreateFixture();

        var count = await fixture.Service.PublishBatchAsync(CancellationToken.None);

        Assert.Equal(1, count);
        Assert.Single(fixture.Publisher.Messages);
        Assert.Equal(OutboxStatus.Processed, fixture.Repository.Outbox.Status);
        Assert.Equal(JobStatus.Queued, fixture.Repository.Job.Status);
        Assert.Equal("Queued", Assert.Single(fixture.Repository.Job.Logs).EventType);
    }

    [Fact]
    public async Task PublishBatchAsync_WhenBrokerDoesNotConfirm_KeepsJobPendingAndSchedulesRetry()
    {
        var fixture = CreateFixture();
        fixture.Publisher.Fail = true;

        await fixture.Service.PublishBatchAsync(CancellationToken.None);

        Assert.Equal(JobStatus.Pending, fixture.Repository.Job.Status);
        Assert.Equal(OutboxStatus.Pending, fixture.Repository.Outbox.Status);
        Assert.Equal(1, fixture.Repository.Outbox.RetryCount);
        Assert.Null(fixture.Repository.Outbox.ProcessedAtUtc);
        Assert.NotNull(fixture.Repository.Outbox.ErrorMessage);
    }

    [Fact]
    public async Task PublishBatchAsync_WhenRetriesAreExhausted_RetainsOutboxForManualRecovery()
    {
        var fixture = CreateFixture(maxRetries: 1);
        fixture.Publisher.Fail = true;

        await fixture.Service.PublishBatchAsync(CancellationToken.None);

        Assert.Equal(OutboxStatus.Failed, fixture.Repository.Outbox.Status);
        Assert.Equal(JobStatus.Pending, fixture.Repository.Job.Status);
        Assert.Equal(1, fixture.Repository.Outbox.RetryCount);
    }

    [Fact]
    public void OutboxMessage_TracksClaimsFailuresAndCompletion()
    {
        var outbox = NewOutbox();
        var now = DateTime.UtcNow;
        outbox.MarkClaimed(Guid.NewGuid(), now.AddSeconds(60));
        outbox.RecordFailure("broker unavailable", 3, now, now.AddSeconds(2));
        Assert.Equal(OutboxStatus.Pending, outbox.Status);
        Assert.Equal(1, outbox.RetryCount);

        outbox.MarkClaimed(Guid.NewGuid(), now.AddSeconds(60));
        outbox.MarkProcessed(now.AddSeconds(1));
        Assert.Equal(OutboxStatus.Processed, outbox.Status);
        Assert.NotNull(outbox.ProcessedAtUtc);
    }

    private static (OutboxPublishingService Service, TestOutboxRepository Repository, TestPublisher Publisher)
        CreateFixture(int maxRetries = 3)
    {
        var jobId = Guid.NewGuid();
        var fileId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var job = new JobEntity(jobId, fileId, JobType.Thumbnail, null, 0, 3, now);
        var message = new FileProcessingMessage(1, Guid.NewGuid(), jobId, fileId, JobType.Thumbnail,
            null, now, "correlation-test");
        var serializer = new SystemTextJsonMessageSerializer();
        var outbox = new OutboxMessageEntity(Guid.NewGuid(), message.MessageId, jobId,
            nameof(FileProcessingMessage), serializer.Serialize(message), now);
        var repository = new TestOutboxRepository(job, outbox);
        var publisher = new TestPublisher();
        var options = Options.Create(new OutboxPublisherOptions
        {
            BatchSize = 10,
            PollIntervalSeconds = 1,
            LeaseDurationSeconds = 60,
            MaxRetries = maxRetries,
            BaseRetryDelaySeconds = 1,
            MaxRetryDelaySeconds = 4
        });
        var service = new OutboxPublishingService(repository, publisher, serializer, options,
            NullLogger<OutboxPublishingService>.Instance);
        return (service, repository, publisher);
    }

    private static OutboxMessageEntity NewOutbox()
    {
        var now = DateTime.UtcNow;
        return new OutboxMessageEntity(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            nameof(FileProcessingMessage), "{}", now);
    }

    private sealed class TestPublisher : IMessagePublisher
    {
        public bool Fail { get; set; }
        public List<FileProcessingMessage> Messages { get; } = [];

        public Task PublishAsync(FileProcessingMessage message, CancellationToken cancellationToken)
        {
            if (Fail) throw new InvalidOperationException("Broker unavailable");
            Messages.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class TestOutboxRepository(JobEntity job, OutboxMessageEntity outbox) : IOutboxRepository
    {
        public JobEntity Job { get; } = job;
        public OutboxMessageEntity Outbox { get; } = outbox;

        public Task<IReadOnlyList<OutboxMessageEntity>> ClaimBatchAsync(Guid leaseToken, DateTime nowUtc,
            DateTime leaseExpiresAtUtc, int batchSize, CancellationToken cancellationToken)
        {
            if (Outbox.Status != OutboxStatus.Pending || Outbox.AvailableAtUtc > nowUtc)
                return Task.FromResult<IReadOnlyList<OutboxMessageEntity>>([]);
            Outbox.MarkClaimed(leaseToken, leaseExpiresAtUtc);
            return Task.FromResult<IReadOnlyList<OutboxMessageEntity>>([Outbox]);
        }

        public Task<bool> MarkPublishedAsync(Guid outboxId, Guid leaseToken, DateTime processedAtUtc,
            CancellationToken cancellationToken)
        {
            if (Outbox.Id != outboxId || Outbox.LockToken != leaseToken) return Task.FromResult(false);
            Outbox.MarkProcessed(processedAtUtc);
            if (Job.Status == JobStatus.Pending)
            {
                var oldStatus = Job.Status;
                Job.MarkQueued(processedAtUtc);
                Job.Logs.Add(new JobLogEntity(Guid.NewGuid(), Job.Id, "Queued", oldStatus, JobStatus.Queued,
                    "RabbitMQ đã xác nhận nhận công việc.", processedAtUtc));
            }
            return Task.FromResult(true);
        }

        public Task<bool> RecordFailureAsync(Guid outboxId, Guid leaseToken, string safeError, int maxRetries,
            DateTime failedAtUtc, DateTime nextAttemptAtUtc, CancellationToken cancellationToken)
        {
            if (Outbox.Id != outboxId || Outbox.LockToken != leaseToken) return Task.FromResult(false);
            Outbox.RecordFailure(safeError, maxRetries, failedAtUtc, nextAttemptAtUtc);
            return Task.FromResult(true);
        }
    }
}
