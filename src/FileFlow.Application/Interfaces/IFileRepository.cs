using FileFlow.Domain.Entities;

namespace FileFlow.Application.Interfaces;

/// <summary>Trừu tượng hóa thao tác metadata để Application không phụ thuộc Entity Framework.</summary>
public interface IFileRepository
{
    Task AddAsync(FileEntity file, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
    Task<FileEntity?> GetByIdAsync(Guid id, bool includeDeleted, bool tracking, CancellationToken cancellationToken);
    Task<(IReadOnlyList<FileEntity> Items, long TotalCount)> GetPageAsync(
        int skip, int pageSize, string? search, bool newestFirst, CancellationToken cancellationToken);
}
