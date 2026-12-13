using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MovieApp.Domain.Entities;

namespace MovieApp.Infrastructure.Persistence.Configurations;

internal sealed class AwardPickPostConfiguration : IEntityTypeConfiguration<AwardPickPost>
{
    public void Configure(EntityTypeBuilder<AwardPickPost> builder)
    {
        builder.ToTable("award_pick_posts");
        builder.HasKey(post => post.ActivityId);
        builder.Property(post => post.ActivityId).ValueGeneratedNever();
        builder.Property(post => post.EventSlug).HasMaxLength(AwardEvent.SlugMaxLength).IsRequired();
        builder.Property(post => post.EventName).IsRequired();
        builder.Property(post => post.Picks).HasColumnType("jsonb").IsRequired();
        builder.HasOne<SocialActivity>()
            .WithOne()
            .HasForeignKey<AwardPickPost>(post => post.ActivityId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
