using FileFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FileFlow.Infrastructure.Persistence;

public sealed class JobLogEntityConfiguration : IEntityTypeConfiguration<JobLogEntity>
{
    public void Configure(EntityTypeBuilder<JobLogEntity> builder)
    {
        builder.ToTable("JobLogs");
        builder.HasKey(log => log.Id);
        builder.Property(log => log.Id).ValueGeneratedNever();
        builder.Property(log => log.EventType).HasMaxLength(40).IsRequired();
        builder.Property(log => log.OldStatus).HasConversion<string>().HasMaxLength(32);
        builder.Property(log => log.NewStatus).HasConversion<string>().HasMaxLength(32);
        builder.Property(log => log.Message).HasMaxLength(500).IsRequired();
        builder.Property(log => log.CreatedAtUtc).IsRequired();
        builder.HasIndex(log => new { log.JobId, log.CreatedAtUtc });
    }
}
