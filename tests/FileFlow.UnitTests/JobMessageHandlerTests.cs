using System.Text.Json;
using FileFlow.Application.Interfaces;
using FileFlow.Application.Messaging;
using FileFlow.Application.Services;
using FileFlow.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FileFlow.UnitTests;

public sealed class JobMessageHandlerTests
{
    [Fact]
    public async Task HandleAsync_WhenMessageIsValid_DelegatesAtomicTransitionToRepository()
    {
        var repository = new TestJobMessageRepository(JobMessageHandlingResult.Started);
        var handler = CreateHandler(repository);
        var message = CreateMessage();

        var result = await handler.HandleAsync(message, CancellationToken.None);

        Assert.Equal(JobMessageHandlingResult.Started, result);
        Assert.Equal(message, repository.Message);
    }

    [Theory]
    [InlineData(0, false, false, false, 1)]
    [InlineData(1, true, false, false, 1)]
    [InlineData(1, false, true, false, 1)]
    [InlineData(1, false, false, true, 1)]
    [InlineData(1, false, false, false, 999)]
    public async Task HandleAsync_WhenMessageHasInvalidIdentityOrType_DoesNotCallRepository(
        int version, bool emptyMessageId, bool emptyJobId, bool emptyFileId, int jobType)
    {
        var repository = new TestJobMessageRepository(JobMessageHandlingResult.Started);
        var message = CreateMessage() with
        {
            Version = version,
            MessageId = emptyMessageId ? Guid.Empty : Guid.NewGuid(),
            JobId = emptyJobId ? Guid.Empty : Guid.NewGuid(),
            FileId = emptyFileId ? Guid.Empty : Guid.NewGuid(),
            JobType = (JobType)jobType
        };

        var result = await CreateHandler(repository).HandleAsync(message, CancellationToken.None);

        Assert.Equal(JobMessageHandlingResult.Invalid, result);
        Assert.Null(repository.Message);
    }

    [Fact]
    public async Task HandleAsync_WhenParametersAreNotJsonObject_RejectsMessage()
    {
        using var parameters = JsonDocument.Parse("[1,2]");
        var message = CreateMessage() with { Parameters = parameters.RootElement.Clone() };
        var repository = new TestJobMessageRepository(JobMessageHandlingResult.Started);

        var result = await CreateHandler(repository).HandleAsync(message, CancellationToken.None);

        Assert.Equal(JobMessageHandlingResult.Invalid, result);
        Assert.Null(repository.Message);
    }

    private static JobMessageHandler CreateHandler(TestJobMessageRepository repository) =>
        new(repository, NullLogger<JobMessageHandler>.Instance);

    private static FileProcessingMessage CreateMessage() =>
        new(1, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), JobType.Thumbnail, null,
            DateTime.UtcNow, "correlation-test");

    private sealed class TestJobMessageRepository(JobMessageHandlingResult result) : IJobMessageRepository
    {
        public FileProcessingMessage? Message { get; private set; }

        public Task<JobMessageHandlingResult> TryStartProcessingAsync(FileProcessingMessage message,
            CancellationToken cancellationToken)
        {
            Message = message;
            return Task.FromResult(result);
        }
    }
}
