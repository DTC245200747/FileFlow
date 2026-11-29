using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FileFlow.Application.DTOs;
using FileFlow.Application.Interfaces;
using FileFlow.Domain.Entities;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FileFlow.IntegrationTests;

public sealed class JobManagementApiTests
{
    [Fact]
    public async Task JobEndpoints_CreateListDetailsLogsCancelAndRetry()
    {
        var fake = new InMemoryJobService();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IJobManagementService>();
                services.AddSingleton<IJobManagementService>(fake);
            });
        });
        using var client = factory.CreateClient();

        var createResponse = await client.PostAsJsonAsync("/api/jobs", new
        {
            fileId = InMemoryJobService.FileId,
            jobType = "Thumbnail",
            parameters = new { width = 320 },
            priority = 2
        });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<JobDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.Equal(JobStatus.Pending, created.Status);
        Assert.Equal(320, created.Parameters?.GetProperty("width").GetInt32());
        Assert.Equal("Created", Assert.Single(created.Logs).EventType);

        var listResponse = await client.GetAsync("/api/jobs?page=1&pageSize=10&status=Pending&jobType=Thumbnail&search=sample");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var list = await listResponse.Content.ReadFromJsonAsync<PagedResult<JobListItemDto>>(JsonOptions);
        Assert.NotNull(list);
        Assert.Equal(created.Id, Assert.Single(list.Items).Id);

        var detailResponse = await client.GetAsync($"/api/jobs/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);
        var detail = await detailResponse.Content.ReadFromJsonAsync<JobDto>(JsonOptions);
        Assert.Equal("sample.pdf", detail?.File?.OriginalFileName);

        var logsResponse = await client.GetAsync($"/api/jobs/{created.Id}/logs");
        Assert.Equal(HttpStatusCode.OK, logsResponse.StatusCode);
        var logs = await logsResponse.Content.ReadFromJsonAsync<JobLogPageDto>(JsonOptions);
        Assert.Equal("Created", Assert.Single(logs!.Items).EventType);

        var cancelResponse = await client.PostAsync($"/api/jobs/{created.Id}/cancel", content: null);
        Assert.Equal(HttpStatusCode.OK, cancelResponse.StatusCode);
        Assert.Equal(JobStatus.Cancelled, (await cancelResponse.Content.ReadFromJsonAsync<JobDto>(JsonOptions))?.Status);

        var retrySeed = await fake.CreateAsync(new CreateJobRequest(InMemoryJobService.FileId, JobType.Thumbnail), CancellationToken.None);
        fake.SetStatus(retrySeed.Id, JobStatus.Failed);
        var retryResponse = await client.PostAsync($"/api/jobs/{retrySeed.Id}/retry", content: null);
        Assert.Equal(HttpStatusCode.OK, retryResponse.StatusCode);
        Assert.Equal(JobStatus.Pending, (await retryResponse.Content.ReadFromJsonAsync<JobDto>(JsonOptions))?.Status);
    }

    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();
    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    [Fact]
    public async Task CreateJob_WithUnsupportedTypeReturnsStructuredBadRequest()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IJobManagementService>();
                services.AddSingleton<IJobManagementService, InMemoryJobService>();
            });
        });
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/jobs", new
        {
            fileId = InMemoryJobService.FileId,
            jobType = "NotAJob",
            priority = 0
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private sealed class InMemoryJobService : IJobManagementService
    {
        public static readonly Guid FileId = Guid.Parse("1d02967b-722d-4fe2-9b26-8df6f4be316a");
        private readonly Dictionary<Guid, JobDto> _items = [];

        public Task<JobDto> CreateAsync(CreateJobRequest request, CancellationToken cancellationToken)
        {
            var now = DateTime.UtcNow;
            var id = Guid.NewGuid();
            var log = new JobLogDto(Guid.NewGuid(), "Created", null, JobStatus.Pending, "Created", now);
            var job = new JobDto(id, request.FileId, new JobFileDto(request.FileId, "sample.pdf", ".pdf", "application/pdf", 20),
                request.JobType, JobStatus.Pending, request.Parameters, request.Priority, 0, 3,
                null, null, now, now, null, null, [log]);
            _items[id] = job;
            return Task.FromResult(job);
        }

        public Task<PagedResult<JobListItemDto>> GetPageAsync(int page, int pageSize, JobStatus? status,
            JobType? jobType, Guid? fileId, string? search, bool newestFirst, CancellationToken cancellationToken)
        {
            var found = _items.Values.Where(job => (!status.HasValue || job.Status == status) &&
                (!jobType.HasValue || job.JobType == jobType) &&
                (string.IsNullOrWhiteSpace(search) || job.File?.OriginalFileName.Contains(search, StringComparison.OrdinalIgnoreCase) == true))
                .Select(job => new JobListItemDto(job.Id, job.FileId, job.File?.OriginalFileName, job.JobType,
                    job.Status, job.Priority, job.RetryCount, job.MaxRetries, job.CreatedAtUtc, job.UpdatedAtUtc)).ToArray();
            var pageItems = found.Skip((page - 1) * pageSize).Take(pageSize).ToArray();
            return Task.FromResult(new PagedResult<JobListItemDto>(pageItems, page, pageSize, found.Length));
        }

        public Task<JobDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(_items.GetValueOrDefault(id));

        public void SetStatus(Guid id, JobStatus status)
        {
            var job = _items[id];
            _items[id] = job with { Status = status };
        }

        public Task<JobDto?> CancelAsync(Guid id, CancellationToken cancellationToken) => Update(id, JobStatus.Cancelled, "Cancelled");
        public Task<JobDto?> RetryAsync(Guid id, CancellationToken cancellationToken) => Update(id, JobStatus.Pending, "Retried");

        public Task<JobLogPageDto?> GetLogsAsync(Guid id, int page, int pageSize, CancellationToken cancellationToken)
        {
            if (!_items.TryGetValue(id, out var job)) return Task.FromResult<JobLogPageDto?>(null);
            return Task.FromResult<JobLogPageDto?>(new JobLogPageDto(job.Logs, page, pageSize, job.Logs.Count));
        }

        private Task<JobDto?> Update(Guid id, JobStatus status, string eventType)
        {
            if (!_items.TryGetValue(id, out var job)) return Task.FromResult<JobDto?>(null);
            var now = DateTime.UtcNow;
            var log = new JobLogDto(Guid.NewGuid(), eventType, job.Status, status, eventType, now);
            var updated = job with { Status = status, UpdatedAtUtc = now, Logs = job.Logs.Append(log).ToArray() };
            _items[id] = updated;
            return Task.FromResult<JobDto?>(updated);
        }
    }
}
