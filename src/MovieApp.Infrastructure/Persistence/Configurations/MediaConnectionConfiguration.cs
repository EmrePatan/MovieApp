using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MovieApp.Domain.Entities;

namespace MovieApp.Infrastructure.Persistence.Configurations;

internal sealed class MediaConnectionConfiguration : IEntityTypeConfiguration<MediaConnection>
{
    public void Configure(EntityTypeBuilder<MediaConnection> builder)
    {
        builder.ToTable("media_connections");

        builder.HasKey(connection => connection.Id);

        builder.Property(connection => connection.Id)
            .ValueGeneratedNever();

        builder.Property(connection => connection.UserId)
            .IsRequired();

        builder.Property(connection => connection.Provider)
            .IsRequired()
            .HasMaxLength(32);

        builder.Property(connection => connection.WebhookTokenHash)
            .IsRequired()
            .HasMaxLength(64);

        builder.Property(connection => connection.IsActive)
            .IsRequired();

        builder.Property(connection => connection.LinkedAtUtc)
            .IsRequired();

        builder.HasIndex(connection => new { connection.UserId, connection.Provider })
            .IsUnique();

        builder.HasIndex(connection => connection.WebhookTokenHash)
            .IsUnique();

        builder.HasOne(connection => connection.User)
            .WithMany()
            .HasForeignKey(connection => connection.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
