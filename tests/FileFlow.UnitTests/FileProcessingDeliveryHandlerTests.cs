using System.Text;
using FileFlow.Application.Messaging;
using FileFlow.Infrastructure.Messaging;
using FileFlow.Worker;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FileFlow.UnitTests;

public sealed class FileProcessingDeliveryHandlerTests
{
    [Fact]
    public async Task HandleAsync_WhenJobStarts_AcknowledgesAfterHandlerCompletes()
    {
        var jobs = new TestJobMessageHandler(JobMessageHandlingResult.Started);
        var acknowledger = new TestAcknowledger();
        var handler = CreateHandler(jobs);

        await handler.HandleAsync(SerializeMessage(), acknowledger, CancellationToken.None);

        Assert.Equal(1, jobs.CallCount);
        Assert.Equal(1, acknowledger.AckCount);
        Assert.Equal(0, acknowledger.RejectCount);
    }

    [Theory]
    [InlineData(JobMessageHandlingResult.AlreadyHandled)]
    [InlineData(JobMessageHandlingResult.Started)]
    public async Task HandleAsync_WhenDuplicateOrStarted_Acknowledges(JobMessageHandlingResult result)
    {
        var acknowledger = new TestAcknowledger();
        await CreateHandler(new TestJobMessageHandler(result))
            .HandleAsync(SerializeMessage(), acknowledger, CancellationToken.None);

        Assert.Equal(1, acknowledger.AckCount);
        Assert.Equal(0, acknowledger.RejectCount);
    }

    [Theory]
    [InlineData(JobMessageHandlingResult.Invalid)]
    [InlineData(JobMessageHandlingResult.JobNotFound)]
    [InlineData(JobMessageHandlingResult.FileNotFound)]
    public async Task HandleAsync_WhenMessageCannotBeProcessed_RejectsToDeadLetter(
        JobMessageHandlingResult result)
    {
        var acknowledger = new TestAcknowledger();
        await CreateHandler(new TestJobMessageHandler(result))
            .HandleAsync(SerializeMessage(), acknowledger, CancellationToken.None);

        Assert.Equal(0, acknowledger.AckCount);
        Assert.Equal(1, acknowledger.RejectCount);
    }

    [Fact]
    public async Task HandleAsync_WhenPublisherAndConsumerRace_WaitsForQueuedCommitThenAcknowledges()
    {
        var jobs = new TestJobMessageHandler(JobMessageHandlingResult.NotReady,
            JobMessageHandlingResult.Started);
        var acknowledger = new TestAcknowledger();

        await CreateHandler(jobs, waitAttempts: 3, waitMilliseconds: 1)
            .HandleAsync(SerializeMessage(), acknowledger, CancellationToken.None);

        Assert.Equal(2, jobs.CallCount);
        Assert.Equal(1, acknowledger.AckCount);
        Assert.Equal(0, acknowledger.RejectCount);
    }

    [Fact]
    public async Task HandleAsync_WhenJobNeverBecomesReady_RejectsToDeadLetterWithoutRequeue()
    {
        var jobs = new TestJobMessageHandler(JobMessageHandlingResult.NotReady);
        var acknowledger = new TestAcknowledger();

        await CreateHandler(jobs, waitAttempts: 2, waitMilliseconds: 1)
            .HandleAsync(SerializeMessage(), acknowledger, CancellationToken.None);

        Assert.Equal(2, jobs.CallCount);
        Assert.Equal(0, acknowledger.AckCount);
        Assert.Equal(1, acknowledger.RejectCount);
    }

    [Theory]
    [InlineData("not-json")]
    [InlineData("{\"messageId\":\"00000000-0000-0000-0000-000000000001\"}")]
    public async Task HandleAsync_WhenPayloadIsMalformed_RejectsToDeadLetter(string payload)
    {
        var jobs = new TestJobMessageHandler(JobMessageHandlingResult.Started);
        var acknowledger = new TestAcknowledger();

        await CreateHandler(jobs).HandleAsync(Encoding.UTF8.GetBytes(payload), acknowledger,
            CancellationToken.None);

        Assert.Equal(0, jobs.CallCount);
        Assert.Equal(1, acknowledger.RejectCount);
    }

    [Fact]
    public async Task HandleAsync_WhenDatabaseHandlerThrows_RejectsToDeadLetter()
    {
        var acknowledger = new TestAcknowledger();
        await CreateHandler(new TestJobMessageHandler(new InvalidOperationException("database failure")))
            .HandleAsync(SerializeMessage(), acknowledger, CancellationToken.None);

        Assert.Equal(0, acknowledger.AckCount);
        Assert.Equal(1, acknowledger.RejectCount);
    }

    private static FileProcessingDeliveryHandler CreateHandler(
        TestJobMessageHandler jobs,
        int waitAttempts = 2,
        int waitMilliseconds = 1) => new(
        new SystemTextJsonMessageSerializer(),
        jobs,
        new RabbitMqOptions
        {
            PendingJobWaitAttempts = waitAttempts,
            PendingJobWaitDelayMilliseconds = waitMilliseconds
        },
        NullLogger<FileProcessingDeliveryHandler>.Instance);

    private static byte[] SerializeMessage()
    {
        var message = new FileProcessingMessage(1, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            FileFlow.Domain.Entities.JobType.Thumbnail, null, DateTime.UtcNow, "test-correlation");
        return Encoding.UTF8.GetBytes(new SystemTextJsonMessageSerializer().Serialize(message));
    }

    private sealed class TestAcknowledger : IMessageDeliveryAcknowledger
    {
        public int AckCount { get; private set; }
        public int RejectCount { get; private set; }

        public Task AcknowledgeAsync(CancellationToken cancellationToken)
        {
            AckCount++;
            return Task.CompletedTask;
        }

        public Task RejectToDeadLetterAsync(CancellationToken cancellationToken)
        {
            RejectCount++;
            return Task.CompletedTask;
        }
    }

    private sealed class TestJobMessageHandler(params object[] results) : IJobMessageHandler
    {
        private int _next;
        public int CallCount => _next;

        public Task<JobMessageHandlingResult> HandleAsync(FileProcessingMessage message,
            CancellationToken cancellationToken)
        {
            var result = results[Math.Min(_next, results.Length - 1)];
            _next++;
            if (result is Exception exception) throw exception;
            return Task.FromResult((JobMessageHandlingResult)result);
        }
    }
}
