using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MovieApp.Domain.Entities;

namespace MovieApp.Infrastructure.Persistence.Configurations;

internal sealed class UserPrivacySettingsConfiguration : IEntityTypeConfiguration<UserPrivacySettings>
{
    public void Configure(EntityTypeBuilder<UserPrivacySettings> builder)
    {
        builder.ToTable("user_privacy_settings");

        builder.HasKey(settings => settings.UserId);
        builder.Property(settings => settings.UserId).ValueGeneratedNever();
        builder.Property(settings => settings.IsPrivate).IsRequired().HasDefaultValue(false);
        builder.Property(settings => settings.ShowWatched).IsRequired().HasDefaultValue(true);
        builder.Property(settings => settings.ShowRatings).IsRequired().HasDefaultValue(true);
        builder.Property(settings => settings.ShowFavorites).IsRequired().HasDefaultValue(true);
        builder.Property(settings => settings.ShowReviews).IsRequired().HasDefaultValue(true);
        builder.Property(settings => settings.PublicProfileEnabled).IsRequired().HasDefaultValue(false);
        builder.Property(settings => settings.PublicHandle).HasMaxLength(PublicProfileHandle.MaxLength);
        builder.Property(settings => settings.PublicShelfMask).IsRequired().HasDefaultValue(0);
        builder.Property(settings => settings.UpdatedAt).IsRequired();

        // One handle, one member. Rows without a handle are not part of the index.
        builder.HasIndex(settings => settings.PublicHandle)
            .IsUnique()
            .HasFilter("\"PublicHandle\" IS NOT NULL")
            .HasDatabaseName("ux_user_privacy_settings_public_handle");

        builder.HasOne<User>()
            .WithOne()
            .HasForeignKey<UserPrivacySettings>(settings => settings.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
