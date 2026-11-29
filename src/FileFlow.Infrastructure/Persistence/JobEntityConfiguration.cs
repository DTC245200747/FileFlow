using FileFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FileFlow.Infrastructure.Persistence;

public sealed class JobEntityConfiguration : IEntityTypeConfiguration<JobEntity>
{
    public void Configure(EntityTypeBuilder<JobEntity> builder)
    {
        builder.ToTable("Jobs");
        builder.HasKey(job => job.Id);
        builder.Property(job => job.Id).ValueGeneratedNever();
        builder.Property(job => job.JobType).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(job => job.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(job => job.Parameters).HasColumnType("jsonb");
        builder.Property(job => job.Priority).IsRequired();
        builder.Property(job => job.RetryCount).IsRequired();
        builder.Property(job => job.MaxRetries).IsRequired();
        builder.Property(job => job.ErrorCode).HasMaxLength(100);
        builder.Property(job => job.ErrorMessage).HasMaxLength(2000);
        builder.Property(job => job.CreatedAtUtc).IsRequired();
        builder.Property(job => job.UpdatedAtUtc).IsRequired();
        builder.HasOne(job => job.File).WithMany().HasForeignKey(job => job.FileId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(job => job.Logs).WithOne(log => log.Job).HasForeignKey(log => log.JobId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(job => job.Results).WithOne(result => result.Job).HasForeignKey(result => result.JobId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(job => job.FileId);
        builder.HasIndex(job => new { job.Status, job.CreatedAtUtc });
        builder.HasIndex(job => new { job.JobType, job.CreatedAtUtc });
    }
}
