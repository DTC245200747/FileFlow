using FileFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FileFlow.Infrastructure.Persistence;

public sealed class FileEntityConfiguration : IEntityTypeConfiguration<FileEntity>
{
    public void Configure(EntityTypeBuilder<FileEntity> builder)
    {
        builder.ToTable("Files");
        builder.HasKey(file => file.Id);
        builder.Property(file => file.Id).ValueGeneratedNever();
        builder.Property(file => file.OriginalFileName).HasMaxLength(255).IsRequired();
        builder.Property(file => file.StoredFileName).HasMaxLength(100).IsRequired();
        builder.Property(file => file.Extension).HasMaxLength(20).IsRequired();
        builder.Property(file => file.ContentType).HasMaxLength(255).IsRequired();
        builder.Property(file => file.SizeBytes).IsRequired();
        builder.Property(file => file.StoragePath).HasMaxLength(512).IsRequired();
        builder.Property(file => file.ChecksumSha256).HasMaxLength(64).IsFixedLength().IsRequired();
        builder.Property(file => file.CreatedAtUtc).IsRequired();
        builder.Property(file => file.IsDeleted).HasDefaultValue(false).IsRequired();

        builder.HasIndex(file => file.StoredFileName).IsUnique();
        builder.HasIndex(file => file.OriginalFileName);
        builder.HasIndex(file => new { file.IsDeleted, file.CreatedAtUtc });
        builder.HasIndex(file => file.ChecksumSha256);
    }
}
