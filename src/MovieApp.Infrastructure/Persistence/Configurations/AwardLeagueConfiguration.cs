using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MovieApp.Domain.Entities;

namespace MovieApp.Infrastructure.Persistence.Configurations;

internal sealed class AwardEventConfiguration : IEntityTypeConfiguration<AwardEvent>
{
    public void Configure(EntityTypeBuilder<AwardEvent> builder)
    {
        builder.ToTable("award_events");
        builder.HasKey(awardEvent => awardEvent.Id);
        builder.Property(awardEvent => awardEvent.Id).ValueGeneratedNever();
        builder.Property(awardEvent => awardEvent.Slug).HasMaxLength(AwardEvent.SlugMaxLength).IsRequired();
        builder.Property(awardEvent => awardEvent.Name).HasMaxLength(AwardEvent.NameMaxLength).IsRequired();
        builder.Property(awardEvent => awardEvent.WikidataId).HasMaxLength(20);
        builder.Property(awardEvent => awardEvent.Status).HasConversion<int>().IsRequired();
        builder.HasIndex(awardEvent => awardEvent.Slug).IsUnique();
        builder.HasIndex(awardEvent => awardEvent.Status);
    }
}

internal sealed class AwardCategoryConfiguration : IEntityTypeConfiguration<AwardCategory>
{
    public void Configure(EntityTypeBuilder<AwardCategory> builder)
    {
        builder.ToTable("award_categories");
        builder.HasKey(category => category.Id);
        builder.Property(category => category.Id).ValueGeneratedNever();
        builder.Property(category => category.Key).HasMaxLength(AwardCategory.KeyMaxLength).IsRequired();
        builder.Property(category => category.Name).HasMaxLength(200).IsRequired();
        builder.HasIndex(category => new { category.EventId, category.Key }).IsUnique();
        builder.HasOne(category => category.Event)
            .WithMany(awardEvent => awardEvent.Categories)
            .HasForeignKey(category => category.EventId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class AwardNomineeConfiguration : IEntityTypeConfiguration<AwardNominee>
{
    public void Configure(EntityTypeBuilder<AwardNominee> builder)
    {
        builder.ToTable("award_nominees");
        builder.HasKey(nominee => nominee.Id);
        builder.Property(nominee => nominee.Id).ValueGeneratedNever();
        builder.Property(nominee => nominee.Key).HasMaxLength(AwardNominee.KeyMaxLength).IsRequired();
        builder.Property(nominee => nominee.DisplayName).HasMaxLength(AwardNominee.DisplayNameMaxLength).IsRequired();
        builder.Property(nominee => nominee.Subtitle).HasMaxLength(AwardNominee.DisplayNameMaxLength);
        builder.HasIndex(nominee => new { nominee.CategoryId, nominee.Key }).IsUnique();
        builder.HasOne(nominee => nominee.Category)
            .WithMany(category => category.Nominees)
            .HasForeignKey(nominee => nominee.CategoryId)
            .OnDelete(DeleteBehavior.Cascade);

        // Catalog rows are never deleted in practice; if one is, the nominee keeps its display name.
        builder.HasOne<Movie>().WithMany().HasForeignKey(nominee => nominee.MovieId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<TvShow>().WithMany().HasForeignKey(nominee => nominee.TvShowId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<Person>().WithMany().HasForeignKey(nominee => nominee.PersonId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<Movie>().WithMany().HasForeignKey(nominee => nominee.ForWorkMovieId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<TvShow>().WithMany().HasForeignKey(nominee => nominee.ForWorkTvShowId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class AwardPredictionConfiguration : IEntityTypeConfiguration<AwardPrediction>
{
    public void Configure(EntityTypeBuilder<AwardPrediction> builder)
    {
        builder.ToTable("award_predictions");
        builder.HasKey(prediction => new { prediction.UserId, prediction.CategoryId });
        builder.HasIndex(prediction => new { prediction.EventId, prediction.UserId });
        builder.HasIndex(prediction => prediction.CategoryId);
        builder.HasIndex(prediction => prediction.NomineeId);
        builder.HasOne<User>().WithMany().HasForeignKey(prediction => prediction.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AwardCategory>().WithMany().HasForeignKey(prediction => prediction.CategoryId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AwardEvent>().WithMany().HasForeignKey(prediction => prediction.EventId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AwardNominee>().WithMany().HasForeignKey(prediction => prediction.NomineeId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class AwardEventResultConfiguration : IEntityTypeConfiguration<AwardEventResult>
{
    public void Configure(EntityTypeBuilder<AwardEventResult> builder)
    {
        builder.ToTable("award_event_results");
        builder.HasKey(result => new { result.EventId, result.UserId });
        builder.HasIndex(result => new { result.EventId, result.Rank });
        builder.HasIndex(result => result.UserId);
        builder.HasOne<AwardEvent>().WithMany().HasForeignKey(result => result.EventId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(result => result.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
