using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FileFlow.Api.DTOs;
using FileFlow.Application.DTOs;
using FileFlow.Application.Interfaces;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FileFlow.IntegrationTests;

public sealed class FileManagementApiTests
{
    [Fact]
    public async Task FileEndpoints_HandleUploadListDetailsDownloadAndDelete()
    {
        var fakeService = new InMemoryFileManagementService();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IFileManagementService>();
                services.AddSingleton<IFileManagementService>(fakeService);
            });
        });
        using var client = factory.CreateClient();

        using var uploadForm = new MultipartFormDataContent();
        using var fileContent = new ByteArrayContent("hello fileflow"u8.ToArray());
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        uploadForm.Add(fileContent, "file", "integration.pdf");
        var uploadResponse = await client.PostAsync("/api/files", uploadForm);
        Assert.Equal(HttpStatusCode.Created, uploadResponse.StatusCode);
        var metadata = await uploadResponse.Content.ReadFromJsonAsync<FileMetadataResponse>();
        Assert.NotNull(metadata);

        using var secondUploadForm = new MultipartFormDataContent();
        using var secondFileContent = new ByteArrayContent("second file"u8.ToArray());
        secondFileContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        secondUploadForm.Add(secondFileContent, "file", "integration-second.pdf");
        var secondUploadResponse = await client.PostAsync("/api/files", secondUploadForm);
        Assert.Equal(HttpStatusCode.Created, secondUploadResponse.StatusCode);
        var secondMetadata = await secondUploadResponse.Content.ReadFromJsonAsync<FileMetadataResponse>();
        Assert.NotNull(secondMetadata);

        var listResponse = await client.GetAsync("/api/files?page=1&pageSize=1&search=integration");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var page = await listResponse.Content.ReadFromJsonAsync<PagedResponse<FileMetadataResponse>>();
        Assert.NotNull(page);
        Assert.Single(page.Items);
        Assert.Equal(2, page.TotalCount);
        var secondPageResponse = await client.GetAsync("/api/files?page=2&pageSize=1&search=integration");
        var secondPage = await secondPageResponse.Content.ReadFromJsonAsync<PagedResponse<FileMetadataResponse>>();
        Assert.NotNull(secondPage);
        Assert.Single(secondPage.Items);
        Assert.NotEqual(page.Items[0].Id, secondPage.Items[0].Id);

        var detailResponse = await client.GetAsync($"/api/files/{metadata.Id}");
        Assert.Equal(HttpStatusCode.OK, detailResponse.StatusCode);

        var downloadResponse = await client.GetAsync($"/api/files/{metadata.Id}/download");
        Assert.Equal(HttpStatusCode.OK, downloadResponse.StatusCode);
        Assert.Equal("application/pdf", downloadResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal("hello fileflow", await downloadResponse.Content.ReadAsStringAsync());

        var deleteResponse = await client.DeleteAsync($"/api/files/{metadata.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/files/{metadata.Id}")).StatusCode);
    }

    [Fact]
    public async Task Upload_WithoutMultipartFile_ReturnsStructuredBadRequest()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IFileManagementService>();
                services.AddSingleton<IFileManagementService, InMemoryFileManagementService>();
            });
        });
        using var client = factory.CreateClient();

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("metadata"), "note");
        var response = await client.PostAsync("/api/files", form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiErrorResponse>();
        Assert.Equal("file_required", error?.Code);

        var invalidIdResponse = await client.GetAsync("/api/files/not-a-guid");
        Assert.Equal(HttpStatusCode.BadRequest, invalidIdResponse.StatusCode);
        var invalidIdError = await invalidIdResponse.Content.ReadFromJsonAsync<ApiErrorResponse>();
        Assert.Equal("invalid_id", invalidIdError?.Code);
    }

    private sealed class InMemoryFileManagementService : IFileManagementService
    {
        private readonly Dictionary<Guid, (FileMetadataDto Metadata, byte[] Content, bool Deleted)> _files = [];

        public async Task<FileMetadataDto> UploadAsync(string originalFileName, string contentType, long sizeBytes, Stream content, CancellationToken cancellationToken)
        {
            using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, cancellationToken);
            var bytes = buffer.ToArray();
            var id = Guid.NewGuid();
            var file = new FileMetadataDto(id, originalFileName, Path.GetExtension(originalFileName), contentType, sizeBytes,
                new string('a', 64), DateTime.UtcNow, null);
            _files[id] = (file, bytes, false);
            return file;
        }

        public Task<PagedResult<FileMetadataDto>> GetPageAsync(int page, int pageSize, string? search, bool newestFirst, CancellationToken cancellationToken)
        {
            var filteredFiles = _files.Values.Where(entry => !entry.Deleted &&
                    (string.IsNullOrWhiteSpace(search) || entry.Metadata.OriginalFileName.Contains(search, StringComparison.OrdinalIgnoreCase)))
                .Select(entry => entry.Metadata)
                .ToArray();
            var files = (newestFirst
                    ? filteredFiles.OrderByDescending(file => file.CreatedAtUtc)
                    : filteredFiles.OrderBy(file => file.CreatedAtUtc))
                .ThenBy(file => file.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToArray();
            return Task.FromResult(new PagedResult<FileMetadataDto>(files, page, pageSize, filteredFiles.LongLength));
        }

        public Task<FileMetadataDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(_files.TryGetValue(id, out var entry) && !entry.Deleted ? entry.Metadata : null);

        public Task<FileDownload?> OpenDownloadAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(_files.TryGetValue(id, out var entry) && !entry.Deleted
                ? new FileDownload(new MemoryStream(entry.Content), entry.Metadata.ContentType, entry.Metadata.OriginalFileName)
                : null);

        public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
        {
            if (!_files.TryGetValue(id, out var entry) || entry.Deleted) return Task.FromResult(false);
            _files[id] = (entry.Metadata, entry.Content, true);
            return Task.FromResult(true);
        }
    }
}
