using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MovieApp.Domain.Entities;

namespace MovieApp.Infrastructure.Persistence.Configurations;

internal sealed class WatchAvailabilitySnapshotConfiguration : IEntityTypeConfiguration<WatchAvailabilitySnapshot>
{
    public void Configure(EntityTypeBuilder<WatchAvailabilitySnapshot> builder)
    {
        builder.ToTable("watch_availability_snapshots", table => table.HasCheckConstraint(
            "CK_watch_availability_snapshots_content_ref",
            "(\"TvShowId\" IS NOT NULL AND \"MovieId\" IS NULL) OR (\"TvShowId\" IS NULL AND \"MovieId\" IS NOT NULL)"));

        builder.HasKey(snapshot => snapshot.Id);

        builder.Property(snapshot => snapshot.Id)
            .ValueGeneratedNever();

        builder.Property(snapshot => snapshot.Region)
            .IsRequired()
            .HasMaxLength(2);

        builder.Property(snapshot => snapshot.ProviderIds)
            .IsRequired();

        builder.HasOne(snapshot => snapshot.Movie)
            .WithMany()
            .HasForeignKey(snapshot => snapshot.MovieId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(snapshot => snapshot.TvShow)
            .WithMany()
            .HasForeignKey(snapshot => snapshot.TvShowId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(snapshot => new { snapshot.MovieId, snapshot.Region })
            .IsUnique()
            .HasFilter("\"MovieId\" IS NOT NULL");

        builder.HasIndex(snapshot => new { snapshot.TvShowId, snapshot.Region })
            .IsUnique()
            .HasFilter("\"TvShowId\" IS NOT NULL");
    }
}
