using System.Text;
using FileFlow.Application.Messaging;
using FileFlow.Application.Interfaces;
using FileFlow.Application.Processing;
using FileFlow.Domain.Entities;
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
        CreateProcessingService(),
        new RabbitMqOptions
        {
            PendingJobWaitAttempts = waitAttempts,
            PendingJobWaitDelayMilliseconds = waitMilliseconds
        },
        NullLogger<FileProcessingDeliveryHandler>.Instance);

    private static JobFileProcessingService CreateProcessingService() => new(
        new ProcessingRepository(), new ProcessorFactory(), new TestStorage(), NullLogger<JobFileProcessingService>.Instance);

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

    private sealed class ProcessingRepository : IFileProcessingRepository
    {
        private static readonly Guid FileId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        public Task<ProcessingJob?> GetJobAsync(Guid jobId, CancellationToken cancellationToken) =>
            Task.FromResult<ProcessingJob?>(new ProcessingJob(jobId, FileId, JobType.Thumbnail, null));
        public Task<IReadOnlyList<ProcessingFile>> GetFilesAsync(IReadOnlyCollection<Guid> fileIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ProcessingFile>>(fileIds.Select(id => new ProcessingFile(id, "input.png", "uploads/input.png", "image/png", 1)).ToArray());
        public Task<JobResultEntity?> GetResultAsync(Guid jobId, CancellationToken cancellationToken) => Task.FromResult<JobResultEntity?>(null);
        public Task<bool?> GetCompletionStateAsync(Guid jobId, CancellationToken cancellationToken) => Task.FromResult<bool?>(true);
        public Task<bool> CompleteAsync(Guid jobId, string fileName, string storagePath, string contentType, long sizeBytes, CancellationToken cancellationToken) => Task.FromResult(true);
        public Task<bool> FailAsync(Guid jobId, string errorCode, string errorMessage, CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private sealed class ProcessorFactory : IFileProcessorFactory
    {
        public IFileProcessor Get(JobType jobType) => new TestProcessor(jobType);
    }

    private sealed class TestProcessor(JobType jobType) : IFileProcessor
    {
        public JobType JobType => jobType;
        public Task<ProcessedFile> ProcessAsync(FileProcessingContext context, CancellationToken cancellationToken) =>
            Task.FromResult(new ProcessedFile([1], "thumbnail.png", "image/png"));
    }

    private sealed class TestStorage : IFileStorage
    {
        public Task<string> SaveAsync(string relativePath, Stream content, CancellationToken cancellationToken) => Task.FromResult("hash");
        public Task<Stream?> OpenReadAsync(string relativePath, CancellationToken cancellationToken) => Task.FromResult<Stream?>(new MemoryStream([1]));
        public Task<string?> MoveToTrashAsync(string relativePath, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
        public Task RestoreFromTrashAsync(string relativePath, string trashPath, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task PurgeTrashAsync(string trashPath, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task DeleteAsync(string relativePath, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
