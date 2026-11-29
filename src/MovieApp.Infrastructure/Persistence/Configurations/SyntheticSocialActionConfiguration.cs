using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MovieApp.Domain.Entities;

namespace MovieApp.Infrastructure.Persistence.Configurations;

internal sealed class SyntheticSocialActionConfiguration : IEntityTypeConfiguration<SyntheticSocialAction>
{
    public void Configure(EntityTypeBuilder<SyntheticSocialAction> builder)
    {
        builder.ToTable("synthetic_social_actions");
        builder.HasKey(action => action.Id);
        builder.Property(action => action.Id).ValueGeneratedNever();
        builder.Property(action => action.BotUserId).IsRequired();
        builder.Property(action => action.ActionType)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(action => action.PayloadJson).IsRequired().HasColumnType("jsonb");
        builder.Property(action => action.DueAtUtc).IsRequired();
        builder.Property(action => action.Status)
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(action => action.IdempotencyKey).IsRequired().HasMaxLength(200);
        builder.Property(action => action.LastError).HasMaxLength(1000);
        builder.Property(action => action.CreatedAt).IsRequired();
        builder.Property(action => action.CompletedAtUtc);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(action => action.BotUserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(action => action.IdempotencyKey).IsUnique();
        builder.HasIndex(action => new { action.Status, action.DueAtUtc });
        builder.HasIndex(action => action.BotUserId);
    }
}
