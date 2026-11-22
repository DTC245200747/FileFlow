using FileFlow.Application.Interfaces;
using FileFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FileFlow.Infrastructure.Persistence;

public sealed class FileRepository(FileFlowDbContext dbContext) : IFileRepository
{
    public Task AddAsync(FileEntity file, CancellationToken cancellationToken) =>
        dbContext.Files.AddAsync(file, cancellationToken).AsTask();

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        dbContext.SaveChangesAsync(cancellationToken);

    public Task<FileEntity?> GetByIdAsync(Guid id, bool includeDeleted, bool tracking, CancellationToken cancellationToken)
    {
        IQueryable<FileEntity> query = dbContext.Files;
        if (!tracking) query = query.AsNoTracking();
        if (!includeDeleted) query = query.Where(file => !file.IsDeleted);
        return query.FirstOrDefaultAsync(file => file.Id == id, cancellationToken);
    }

    public async Task<(IReadOnlyList<FileEntity> Items, long TotalCount)> GetPageAsync(
        int skip,
        int pageSize,
        string? search,
        bool newestFirst,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Files.AsNoTracking().Where(file => !file.IsDeleted);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(file => file.OriginalFileName.ToLower().Contains(term));
        }

        var totalCount = await query.LongCountAsync(cancellationToken);
        var ordered = newestFirst
            ? query.OrderByDescending(file => file.CreatedAtUtc)
            : query.OrderBy(file => file.CreatedAtUtc);
        var files = await ordered.ThenBy(file => file.Id)
            .Skip(skip)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (files, totalCount);
    }
}
