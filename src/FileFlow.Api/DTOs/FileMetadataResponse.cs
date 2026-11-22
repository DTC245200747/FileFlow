namespace FileFlow.Api.DTOs;

public sealed record FileMetadataResponse(
    Guid Id,
    string OriginalFileName,
    string Extension,
    string ContentType,
    long SizeBytes,
    string ChecksumSha256,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, long TotalCount);

public sealed record ApiErrorResponse(string Code, string Message);
