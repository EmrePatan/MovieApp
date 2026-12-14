using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MovieApp.Domain.Entities;

namespace MovieApp.Infrastructure.Persistence.Configurations;

internal sealed class UserWatchGoalConfiguration : IEntityTypeConfiguration<UserWatchGoal>
{
    public void Configure(EntityTypeBuilder<UserWatchGoal> builder)
    {
        builder.ToTable("user_watch_goals", table =>
        {
            table.HasCheckConstraint(
                "CK_user_watch_goals_movie_target",
                $"\"MovieTarget\" BETWEEN {UserWatchGoal.MinMovieTarget} AND {UserWatchGoal.MaxMovieTarget}");
            table.HasCheckConstraint(
                "CK_user_watch_goals_show_target",
                $"\"ShowTarget\" IS NULL OR \"ShowTarget\" BETWEEN {UserWatchGoal.MinShowTarget} AND {UserWatchGoal.MaxShowTarget}");
        });

        builder.HasKey(goal => new { goal.UserId, goal.Year });

        builder.Property(goal => goal.MovieTarget).IsRequired();

        builder.Property(goal => goal.CreatedAtUtc).IsRequired();

        builder.Property(goal => goal.UpdatedAtUtc).IsRequired();

        builder.HasOne(goal => goal.User)
            .WithMany()
            .HasForeignKey(goal => goal.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
