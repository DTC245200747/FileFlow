namespace FileFlow.Application.DTOs;

/// <summary>Thông tin an toàn được phép trả về cho client.</summary>
public sealed record FileMetadataDto(
    Guid Id,
    string OriginalFileName,
    string Extension,
    string ContentType,
    long SizeBytes,
    string ChecksumSha256,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    long TotalCount);

public sealed record FileDownload(Stream Content, string ContentType, string DownloadFileName);
