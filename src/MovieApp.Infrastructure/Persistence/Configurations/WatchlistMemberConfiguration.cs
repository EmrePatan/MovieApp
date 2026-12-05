using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MovieApp.Domain.Entities;

namespace MovieApp.Infrastructure.Persistence.Configurations;

internal sealed class WatchlistMemberConfiguration : IEntityTypeConfiguration<WatchlistMember>
{
    public void Configure(EntityTypeBuilder<WatchlistMember> builder)
    {
        builder.ToTable("watchlist_members");

        builder.HasKey(member => member.Id);

        builder.Property(member => member.Id)
            .ValueGeneratedNever();

        builder.Property(member => member.Status)
            .IsRequired();

        builder.Property(member => member.InvitedAtUtc)
            .IsRequired();

        builder.HasOne(member => member.Watchlist)
            .WithMany(watchlist => watchlist.Members)
            .HasForeignKey(member => member.WatchlistId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(member => member.User)
            .WithMany()
            .HasForeignKey(member => member.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(member => member.InvitedByUserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(member => new { member.WatchlistId, member.UserId })
            .IsUnique();

        builder.HasIndex(member => new { member.UserId, member.Status });
    }
}
