using FileFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FileFlow.Infrastructure.Persistence;

public sealed class JobResultEntityConfiguration : IEntityTypeConfiguration<JobResultEntity>
{
    public void Configure(EntityTypeBuilder<JobResultEntity> builder)
    {
        builder.ToTable("JobResults");
        builder.HasKey(result => result.Id);
        builder.Property(result => result.Id).ValueGeneratedNever();
        builder.Property(result => result.ResultFileName).HasMaxLength(255).IsRequired();
        builder.Property(result => result.StoragePath).HasMaxLength(512).IsRequired();
        builder.Property(result => result.ContentType).HasMaxLength(255).IsRequired();
        builder.Property(result => result.SizeBytes).IsRequired();
        builder.Property(result => result.CreatedAtUtc).IsRequired();
        builder.HasIndex(result => result.JobId).IsUnique();
    }
}
