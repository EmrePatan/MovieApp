using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MovieApp.Domain.Entities;

namespace MovieApp.Infrastructure.Persistence.Configurations;

internal sealed class WatchTogetherPostConfiguration : IEntityTypeConfiguration<WatchTogetherPost>
{
    public void Configure(EntityTypeBuilder<WatchTogetherPost> builder)
    {
        builder.ToTable("watch_together_posts");
        builder.HasKey(post => post.ActivityId);
        builder.Property(post => post.ActivityId).ValueGeneratedNever();
        builder.HasIndex(post => post.RoomId).IsUnique();
        builder.HasOne<SocialActivity>()
            .WithOne()
            .HasForeignKey<WatchTogetherPost>(post => post.ActivityId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class WatchTogetherPostFilmConfiguration : IEntityTypeConfiguration<WatchTogetherPostFilm>
{
    public void Configure(EntityTypeBuilder<WatchTogetherPostFilm> builder)
    {
        builder.ToTable("watch_together_post_films");
        builder.HasKey(film => new { film.ActivityId, film.Position });
        builder.Property(film => film.Position).ValueGeneratedNever();
        builder.HasOne<WatchTogetherPost>()
            .WithMany(post => post.Films)
            .HasForeignKey(film => film.ActivityId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class WatchTogetherPostMemberConfiguration : IEntityTypeConfiguration<WatchTogetherPostMember>
{
    public void Configure(EntityTypeBuilder<WatchTogetherPostMember> builder)
    {
        builder.ToTable("watch_together_post_members");
        builder.HasKey(member => new { member.ActivityId, member.UserId });
        builder.HasIndex(member => member.UserId);
        builder.HasOne<WatchTogetherPost>()
            .WithMany(post => post.Members)
            .HasForeignKey(member => member.ActivityId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(member => member.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
