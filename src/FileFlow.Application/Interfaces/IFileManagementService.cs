using FileFlow.Application.DTOs;

namespace FileFlow.Application.Interfaces;

public interface IFileManagementService
{
    Task<FileMetadataDto> UploadAsync(string originalFileName, string contentType, long sizeBytes, Stream content, CancellationToken cancellationToken);
    Task<PagedResult<FileMetadataDto>> GetPageAsync(int page, int pageSize, string? search, bool newestFirst, CancellationToken cancellationToken);
    Task<FileMetadataDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<FileDownload?> OpenDownloadAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);
}
