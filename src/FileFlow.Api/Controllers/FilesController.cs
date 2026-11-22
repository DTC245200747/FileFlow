using FileFlow.Api.DTOs;
using FileFlow.Application.DTOs;
using FileFlow.Application.Interfaces;
using FileFlow.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace FileFlow.Api.Controllers;

[ApiController]
[Route("api/files")]
public sealed class FilesController(IFileManagementService fileManagementService) : ControllerBase
{
    /// <summary>Tải một tệp mới lên hệ thống.</summary>
    [HttpPost]
    [Consumes("multipart/form-data")]
    [ProducesResponseType<FileMetadataResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<FileMetadataResponse>> Upload(
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null)
            throw new FileFlowException("file_required", "Request cần có trường multipart 'file'.", 400);

        await using var stream = file.OpenReadStream();
        var metadata = await fileManagementService.UploadAsync(
            file.FileName,
            file.ContentType,
            file.Length,
            stream,
            cancellationToken);

        var response = ToResponse(metadata);
        return CreatedAtAction(nameof(GetById), new { id = response.Id }, response);
    }

    /// <summary>Xem danh sách metadata, có tìm kiếm và phân trang.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResponse<FileMetadataResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResponse<FileMetadataResponse>>> GetPage(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        [FromQuery] bool newestFirst = true,
        CancellationToken cancellationToken = default)
    {
        var result = await fileManagementService.GetPageAsync(page, pageSize, search, newestFirst, cancellationToken);
        return Ok(new PagedResponse<FileMetadataResponse>(result.Items.Select(ToResponse).ToArray(), result.Page, result.PageSize, result.TotalCount));
    }

    /// <summary>Xem metadata của một tệp.</summary>
    [HttpGet("{id}")]
    [ProducesResponseType<FileMetadataResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FileMetadataResponse>> GetById(string id, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(id, out var fileId))
            throw new FileFlowException("invalid_id", "id phải là một Guid hợp lệ.", 400);

        var metadata = await fileManagementService.GetByIdAsync(fileId, cancellationToken);
        return metadata is null ? NotFound(new ApiErrorResponse("file_not_found", "Không tìm thấy tệp.")) : Ok(ToResponse(metadata));
    }

    /// <summary>Tải nội dung tệp xuống bằng tên gốc.</summary>
    [HttpGet("{id}/download")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Download(string id, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(id, out var fileId))
            throw new FileFlowException("invalid_id", "id phải là một Guid hợp lệ.", 400);

        var download = await fileManagementService.OpenDownloadAsync(fileId, cancellationToken);
        if (download is null)
            return NotFound(new ApiErrorResponse("file_not_found", "Không tìm thấy tệp hoặc nội dung tệp không còn trên storage."));

        return File(download.Content, download.ContentType, download.DownloadFileName);
    }

    /// <summary>Xóa mềm metadata và dọn nội dung khỏi storage.</summary>
    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(string id, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(id, out var fileId))
            throw new FileFlowException("invalid_id", "id phải là một Guid hợp lệ.", 400);

        var deleted = await fileManagementService.DeleteAsync(fileId, cancellationToken);
        return deleted ? NoContent() : NotFound(new ApiErrorResponse("file_not_found", "Không tìm thấy tệp."));
    }

    private static FileMetadataResponse ToResponse(FileMetadataDto metadata) => new(
        metadata.Id,
        metadata.OriginalFileName,
        metadata.Extension,
        metadata.ContentType,
        metadata.SizeBytes,
        metadata.ChecksumSha256,
        metadata.CreatedAtUtc,
        metadata.UpdatedAtUtc);
}
