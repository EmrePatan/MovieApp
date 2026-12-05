using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MovieApp.Domain.Entities;

namespace MovieApp.Infrastructure.Persistence.Configurations;

internal sealed class DailyPuzzleConfiguration : IEntityTypeConfiguration<DailyPuzzle>
{
    public void Configure(EntityTypeBuilder<DailyPuzzle> builder)
    {
        builder.ToTable("daily_puzzles");

        builder.HasKey(puzzle => puzzle.PuzzleDate);
        builder.Property(puzzle => puzzle.PuzzleDate).ValueGeneratedNever();

        builder.HasOne(puzzle => puzzle.Movie)
            .WithMany()
            .HasForeignKey(puzzle => puzzle.MovieId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(puzzle => puzzle.MovieId);
    }
}

internal sealed class DailyPuzzleAttemptConfiguration : IEntityTypeConfiguration<DailyPuzzleAttempt>
{
    public void Configure(EntityTypeBuilder<DailyPuzzleAttempt> builder)
    {
        builder.ToTable("daily_puzzle_attempts");

        builder.HasKey(attempt => attempt.Id);
        builder.Property(attempt => attempt.Id).ValueGeneratedNever();
        builder.Property(attempt => attempt.PlayerKeyHash).HasMaxLength(64).IsRequired();
        builder.Property(attempt => attempt.Guesses).HasColumnType("uuid[]").IsRequired();
        builder.Property(attempt => attempt.Version).IsConcurrencyToken();

        // One attempt per player per day: a second start can only find the first.
        builder.HasIndex(attempt => new { attempt.PuzzleDate, attempt.PlayerKeyHash }).IsUnique();

        // A deleted account keeps its anonymous rows; they just stop counting toward anyone.
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(attempt => attempt.UserId)
            .OnDelete(DeleteBehavior.SetNull);

        // Stats read all of one user's rows; the partial index skips the anonymous majority.
        builder.HasIndex(attempt => new { attempt.UserId, attempt.PuzzleDate })
            .HasFilter("\"UserId\" IS NOT NULL");
        builder.HasIndex(attempt => attempt.PlayerKeyHash);
    }
}
