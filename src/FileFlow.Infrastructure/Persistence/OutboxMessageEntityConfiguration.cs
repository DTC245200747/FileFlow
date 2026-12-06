using FileFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FileFlow.Infrastructure.Persistence;

public sealed class OutboxMessageEntityConfiguration : IEntityTypeConfiguration<OutboxMessageEntity>
{
    public void Configure(EntityTypeBuilder<OutboxMessageEntity> builder)
    {
        builder.ToTable("OutboxMessages");
        builder.HasKey(message => message.Id);
        builder.Property(message => message.Id).ValueGeneratedNever();
        builder.Property(message => message.MessageId).IsRequired();
        builder.Property(message => message.MessageType).HasMaxLength(150).IsRequired();
        builder.Property(message => message.Payload).HasColumnType("jsonb").IsRequired();
        builder.Property(message => message.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(message => message.ErrorMessage).HasMaxLength(500);
        builder.Property(message => message.CreatedAtUtc).IsRequired();
        builder.Property(message => message.LastAttemptAtUtc);
        builder.Property(message => message.AvailableAtUtc).IsRequired();
        builder.HasOne<JobEntity>().WithMany().HasForeignKey(message => message.JobId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(message => message.MessageId).IsUnique();
        builder.HasIndex(message => new { message.Status, message.AvailableAtUtc, message.CreatedAtUtc });
        builder.HasIndex(message => message.JobId);
    }
}
