using System.Reflection;
using FileFlow.Application.DTOs;
using FileFlow.Application.Interfaces;
using FileFlow.Application.Messaging;
using FileFlow.Application.Services;
using FileFlow.Domain.Entities;
using Microsoft.Extensions.Options;
using Xunit;

namespace FileFlow.UnitTests;

public sealed class JobManagementServiceTests
{
    [Fact]
    public async Task CreateAsync_CreatesPendingJobAndCreationLog()
    {
        var (service, jobs, _) = CreateService();
        var result = await service.CreateAsync(Request(), CancellationToken.None);

        Assert.Equal(JobStatus.Pending, result.Status);
        Assert.Equal(0, result.RetryCount);
        Assert.Equal(3, result.MaxRetries);
        Assert.Single(result.Logs);
        Assert.Equal("Created", result.Logs[0].EventType);
        Assert.Equal(JobStatus.Pending, result.Logs[0].NewStatus);
        Assert.Equal(result.Id, Assert.Single(jobs.Items).Id);
        Assert.Single(jobs.OutboxItems);
        Assert.Equal(nameof(FileProcessingMessage), jobs.OutboxItems[0].MessageType);
        var message = new SystemTextJsonMessageSerializer().Deserialize<FileProcessingMessage>(jobs.OutboxItems[0].Payload);
        Assert.Equal(result.Id, message.JobId);
        Assert.Equal(result.FileId, message.FileId);
    }

    [Fact]
    public async Task CreateAsync_RejectsMissingOrSoftDeletedFile()
    {
        var (service, _, files) = CreateService();
        files.File = null;
        var missing = await Assert.ThrowsAsync<FileFlowException>(() => service.CreateAsync(Request(), CancellationToken.None));
        Assert.Equal("file_not_found", missing.Code);

        files.File = MakeFile(isDeleted: true);
        var deleted = await Assert.ThrowsAsync<FileFlowException>(() => service.CreateAsync(Request(), CancellationToken.None));
        Assert.Equal("file_not_found", deleted.Code);
    }

    [Fact]
    public async Task CreateAsync_RejectsUnknownTypeAndInvalidParameters()
    {
        var (service, _, _) = CreateService();
        var invalidType = await Assert.ThrowsAsync<FileFlowException>(() => service.CreateAsync(
            Request(jobType: (JobType)999), CancellationToken.None));
        Assert.Equal("invalid_job_type", invalidType.Code);

        var invalidParameters = await Assert.ThrowsAsync<FileFlowException>(() => service.CreateAsync(
            Request(parameters: System.Text.Json.JsonDocument.Parse("[1,2]").RootElement), CancellationToken.None));
        Assert.Equal("invalid_parameters", invalidParameters.Code);
    }

    [Fact]
    public async Task CancelAsync_CancelsPendingJobAndWritesLog()
    {
        var (service, jobs, _) = CreateService();
        var created = await service.CreateAsync(Request(), CancellationToken.None);

        var cancelled = await service.CancelAsync(created.Id, CancellationToken.None);

        Assert.NotNull(cancelled);
        Assert.Equal(JobStatus.Cancelled, cancelled.Status);
        Assert.Equal(new[] { "Created", "Cancelled" }, cancelled.Logs.Select(log => log.EventType));
        Assert.Equal(JobStatus.Pending, jobs.Items[0].Logs.Last().OldStatus);
    }

    [Theory]
    [InlineData(JobStatus.Completed)]
    [InlineData(JobStatus.Failed)]
    [InlineData(JobStatus.Cancelled)]
    public async Task CancelAsync_RejectsNonPendingJob(JobStatus status)
    {
        var (service, jobs, _) = CreateService();
        var created = await service.CreateAsync(Request(), CancellationToken.None);
        SetStatus(jobs.Items[0], status);

        var exception = await Assert.ThrowsAsync<FileFlowException>(() => service.CancelAsync(created.Id, CancellationToken.None));

        Assert.Equal("invalid_job_transition", exception.Code);
    }

    [Fact]
    public async Task RetryAsync_ResetsFailedJobAndWritesLog()
    {
        var (service, jobs, _) = CreateService();
        var created = await service.CreateAsync(Request(), CancellationToken.None);
        SetStatus(jobs.Items[0], JobStatus.Failed);
        SetProperty(jobs.Items[0], "ErrorCode", "worker_error");
        SetProperty(jobs.Items[0], "ErrorMessage", "safe message");
        SetProperty(jobs.Items[0], "CompletedAtUtc", DateTime.UtcNow);

        var retried = await service.RetryAsync(created.Id, CancellationToken.None);

        Assert.NotNull(retried);
        Assert.Equal(JobStatus.Pending, retried.Status);
        Assert.Equal(1, retried.RetryCount);
        Assert.Null(retried.ErrorCode);
        Assert.Null(retried.ErrorMessage);
        Assert.Null(retried.CompletedAtUtc);
        Assert.Equal("Retried", retried.Logs.Last().EventType);
        Assert.Equal(JobStatus.Failed, retried.Logs.Last().OldStatus);
        Assert.Equal(2, jobs.OutboxItems.Count);
    }

    [Fact]
    public async Task RetryAsync_RejectsExceededLimitAndCompletedJob()
    {
        var (service, jobs, _) = CreateService();
        var created = await service.CreateAsync(Request(), CancellationToken.None);
        SetStatus(jobs.Items[0], JobStatus.Failed);
        SetProperty(jobs.Items[0], "RetryCount", 3);
        var exhausted = await Assert.ThrowsAsync<FileFlowException>(() => service.RetryAsync(created.Id, CancellationToken.None));
        Assert.Equal("max_retries_exceeded", exhausted.Code);

        SetStatus(jobs.Items[0], JobStatus.Completed);
        var completed = await Assert.ThrowsAsync<FileFlowException>(() => service.RetryAsync(created.Id, CancellationToken.None));
        Assert.Equal("invalid_job_transition", completed.Code);
    }

    [Fact]
    public void StateTransitionPolicy_AllowsOnlyImplementedTransitionsThroughPhaseSeven()
    {
        Assert.True(JobStateTransitions.IsAllowed(JobStatus.Pending, JobStatus.Cancelled));
        Assert.True(JobStateTransitions.IsAllowed(JobStatus.Failed, JobStatus.Pending));
        Assert.True(JobStateTransitions.IsAllowed(JobStatus.Queued, JobStatus.Processing));
        Assert.False(JobStateTransitions.IsAllowed(JobStatus.Completed, JobStatus.Pending));
        Assert.False(JobStateTransitions.IsAllowed(JobStatus.Cancelled, JobStatus.Processing));
        Assert.False(JobStateTransitions.IsAllowed(JobStatus.Cancelled, JobStatus.Completed));
        Assert.False(JobStateTransitions.IsAllowed(JobStatus.Pending, JobStatus.Processing));
        Assert.False(JobStateTransitions.IsAllowed(JobStatus.Pending, JobStatus.Completed));
        Assert.True(JobStateTransitions.IsAllowed(JobStatus.Processing, JobStatus.Completed));
        Assert.True(JobStateTransitions.IsAllowed(JobStatus.Processing, JobStatus.Failed));
        Assert.False(JobStateTransitions.IsAllowed(JobStatus.Cancelled, JobStatus.Processing));
    }

    private static CreateJobRequest Request(JobType jobType = JobType.Thumbnail, System.Text.Json.JsonElement? parameters = null) =>
        new(Guid.Parse("a950f325-d0e4-41d6-b32f-32571df74819"), jobType, parameters, 0);

    private static (JobManagementService Service, TestJobRepository Jobs, TestFileRepository Files) CreateService()
    {
        var jobs = new TestJobRepository();
        var files = new TestFileRepository { File = MakeFile() };
        return (new JobManagementService(jobs, files, new SystemTextJsonMessageSerializer(),
            Options.Create(new JobOptions { DefaultMaxRetries = 3 })), jobs, files);
    }

    private static FileEntity MakeFile(bool isDeleted = false)
    {
        var file = new FileEntity(Guid.Parse("a950f325-d0e4-41d6-b32f-32571df74819"), "input.pdf", "stored.pdf", ".pdf",
            "application/pdf", 12, "uploads/stored.pdf", new string('a', 64), DateTime.UtcNow);
        if (isDeleted) file.MarkDeleted(DateTime.UtcNow);
        return file;
    }

    private static void SetStatus(JobEntity job, JobStatus status) => SetProperty(job, "Status", status);

    private static void SetProperty<T>(object instance, string propertyName, T value) =>
        typeof(JobEntity).GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public)!
            .GetSetMethod(nonPublic: true)!.Invoke(instance, [value]);

    private sealed class TestJobRepository : IJobRepository
    {
        public List<JobEntity> Items { get; } = [];
        public List<OutboxMessageEntity> OutboxItems { get; } = [];
        public Task AddAsync(JobEntity job, OutboxMessageEntity outboxMessage, CancellationToken cancellationToken)
        {
            Items.Add(job);
            OutboxItems.Add(outboxMessage);
            return Task.CompletedTask;
        }
        public Task AddOutboxAsync(OutboxMessageEntity outboxMessage, CancellationToken cancellationToken)
        {
            OutboxItems.Add(outboxMessage);
            return Task.CompletedTask;
        }
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<JobEntity?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Items.FirstOrDefault(job => job.Id == id));
        public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Items.Any(job => job.Id == id));
        public Task<(IReadOnlyList<JobEntity> Items, long TotalCount)> GetPageAsync(int skip, int pageSize,
            JobStatus? status, JobType? jobType, Guid? fileId, string? search, bool newestFirst, CancellationToken cancellationToken) =>
            Task.FromResult<(IReadOnlyList<JobEntity>, long)>((Items, Items.Count));
        public Task<(IReadOnlyList<JobLogEntity> Items, long TotalCount)> GetLogsAsync(Guid id, int skip, int pageSize,
            CancellationToken cancellationToken)
        {
            var logs = Items.First(job => job.Id == id).Logs.OrderBy(log => log.CreatedAtUtc).ToArray();
            return Task.FromResult<(IReadOnlyList<JobLogEntity>, long)>((logs, logs.LongLength));
        }
    }

    private sealed class TestFileRepository : IFileRepository
    {
        public FileEntity? File { get; set; }
        public Task AddAsync(FileEntity file, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<FileEntity?> GetByIdAsync(Guid id, bool includeDeleted, bool tracking, CancellationToken cancellationToken) =>
            Task.FromResult(File?.Id == id && (includeDeleted || !File.IsDeleted) ? File : null);
        public Task<(IReadOnlyList<FileEntity> Items, long TotalCount)> GetPageAsync(int skip, int pageSize,
            string? search, bool newestFirst, CancellationToken cancellationToken) =>
            Task.FromResult<(IReadOnlyList<FileEntity>, long)>(([], 0));
    }
}
