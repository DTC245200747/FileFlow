using FileFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FileFlow.Infrastructure.Persistence;

public sealed class FileFlowDbContext(DbContextOptions<FileFlowDbContext> options) : DbContext(options)
{
    public DbSet<FileEntity> Files => Set<FileEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(FileFlowDbContext).Assembly);
    }
}
