using FileFlow.Application.DTOs;
using FileFlow.Application.Interfaces;
using FileFlow.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FileFlow.Application.Services;

public sealed class FileManagementService(
    IFileRepository repository,
    IFileStorage storage,
    IOptions<FileUploadOptions> uploadOptions,
    ILogger<FileManagementService> logger) : IFileManagementService
{
    private readonly FileUploadValidator _validator = new(uploadOptions.Value);

    public async Task<FileMetadataDto> UploadAsync(
        string originalFileName,
        string contentType,
        long sizeBytes,
        Stream content,
        CancellationToken cancellationToken)
    {
        var safeOriginalName = SanitizeFileName(originalFileName);
        var validationError = _validator.Validate(safeOriginalName, contentType, sizeBytes);
        if (validationError != FileUploadValidationError.None)
            throw CreateValidationException(validationError);

        var extension = Path.GetExtension(safeOriginalName).ToLowerInvariant();
        var storedFileName = StoredFileNameGenerator.Create(extension);
        var storagePath = $"uploads/{storedFileName}";
        var id = Guid.NewGuid();
        var checksum = await storage.SaveAsync(storagePath, content, cancellationToken);

        var file = new FileEntity(
            id,
            safeOriginalName,
            storedFileName,
            extension,
            contentType.Trim(),
            sizeBytes,
            storagePath,
            checksum,
            DateTime.UtcNow);

        try
        {
            await repository.AddAsync(file, cancellationToken);
            await repository.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Nếu DB không ghi được, dọn tệp vừa tạo để tránh tệp mồ côi.
            try
            {
                await storage.DeleteAsync(storagePath, CancellationToken.None);
            }
            catch (Exception cleanupException)
            {
                logger.LogError(cleanupException, "Không thể dọn tệp mồ côi {FileId} tại {StoragePath}.", id, storagePath);
            }

            throw;
        }

        return ToDto(file);
    }

    public async Task<PagedResult<FileMetadataDto>> GetPageAsync(
        int page,
        int pageSize,
        string? search,
        bool newestFirst,
        CancellationToken cancellationToken)
    {
        if (page < 1 || pageSize is < 1 or > 100 || (long)(page - 1) * pageSize > int.MaxValue)
            throw new FileFlowException("invalid_pagination", "page phải từ 1 và pageSize phải trong khoảng 1–100.", 400);
        if (search?.Length > 255)
            throw new FileFlowException("invalid_search", "Từ khóa tìm kiếm không được vượt quá 255 ký tự.", 400);

        var (files, totalCount) = await repository.GetPageAsync(
            (page - 1) * pageSize, pageSize, search, newestFirst, cancellationToken);
        return new PagedResult<FileMetadataDto>(files.Select(ToDto).ToArray(), page, pageSize, totalCount);
    }

    public async Task<FileMetadataDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var file = await repository.GetByIdAsync(id, includeDeleted: false, tracking: false, cancellationToken);
        return file is null ? null : ToDto(file);
    }

    public async Task<FileDownload?> OpenDownloadAsync(Guid id, CancellationToken cancellationToken)
    {
        var file = await repository.GetByIdAsync(id, includeDeleted: false, tracking: false, cancellationToken);
        if (file is null) return null;

        var stream = await storage.OpenReadAsync(file.StoragePath, cancellationToken);
        return stream is null ? null : new FileDownload(stream, file.ContentType, file.OriginalFileName);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var file = await repository.GetByIdAsync(id, includeDeleted: false, tracking: true, cancellationToken);
        if (file is null) return false;

        // Đưa tệp vào vùng tạm cùng ổ đĩa để có thể khôi phục nếu DB thất bại.
        var trashPath = await storage.MoveToTrashAsync(file.StoragePath, cancellationToken);
        file.MarkDeleted(DateTime.UtcNow);
        try
        {
            await repository.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            file.UndoDelete();
            if (trashPath is not null)
            {
                try
                {
                    await storage.RestoreFromTrashAsync(file.StoragePath, trashPath, CancellationToken.None);
                }
                catch (Exception restoreException)
                {
                    logger.LogError(restoreException, "Không thể khôi phục tệp {FileId} sau khi DB thất bại.", id);
                }
            }

            throw;
        }

        if (trashPath is not null)
        {
            try
            {
                await storage.PurgeTrashAsync(trashPath, cancellationToken);
            }
            catch (Exception cleanupException)
            {
                // DB đã xóa mềm thành công; lỗi dọn vùng tạm không làm lộ tệp qua API.
                logger.LogError(cleanupException, "Không thể dọn tệp đã xóa mềm {FileId}.", id);
            }
        }

        return true;
    }

    private static string SanitizeFileName(string fileName)
    {
        var leafName = Path.GetFileName((fileName ?? string.Empty).Replace('\\', '/')).Trim();
        return new string(leafName.Where(character => !char.IsControl(character)).ToArray());
    }

    private static FileFlowException CreateValidationException(FileUploadValidationError error) => error switch
    {
        FileUploadValidationError.InvalidFileName => new("invalid_file_name", "Tên tệp không hợp lệ hoặc vượt quá 255 ký tự.", 400),
        FileUploadValidationError.Empty => new("empty_file", "Tệp tải lên không được rỗng.", 400),
        FileUploadValidationError.TooLarge => new("file_too_large", "Tệp vượt quá dung lượng tối đa được cấu hình.", 413),
        FileUploadValidationError.UnsupportedExtension => new("unsupported_extension", "Phần mở rộng tệp không được hỗ trợ.", 415),
        FileUploadValidationError.UnsupportedContentType => new("unsupported_content_type", "MIME type không khớp với phần mở rộng được hỗ trợ.", 415),
        _ => new("invalid_file", "Tệp không hợp lệ.", 400)
    };

    private static FileMetadataDto ToDto(FileEntity file) => new(
        file.Id,
        file.OriginalFileName,
        file.Extension,
        file.ContentType,
        file.SizeBytes,
        file.ChecksumSha256,
        file.CreatedAtUtc,
        file.UpdatedAtUtc);
}
