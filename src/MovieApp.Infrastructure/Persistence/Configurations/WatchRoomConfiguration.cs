using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MovieApp.Domain.Entities;

namespace MovieApp.Infrastructure.Persistence.Configurations;

internal sealed class WatchRoomConfiguration : IEntityTypeConfiguration<WatchRoom>
{
    public void Configure(EntityTypeBuilder<WatchRoom> builder)
    {
        builder.ToTable("watch_rooms");
        builder.HasKey(room => room.Id);
        builder.Property(room => room.Id).ValueGeneratedNever();
        builder.Property(room => room.InviteTokenHash).HasMaxLength(128).IsRequired();
        builder.Property(room => room.Region).HasMaxLength(2).IsRequired();
        builder.Property(room => room.Status).HasConversion<int>().IsRequired();
        builder.HasIndex(room => room.InviteTokenHash).IsUnique();
        builder.HasIndex(room => room.ExpiresAtUtc);
        builder.HasIndex(room => room.HostUserId);
        builder.HasOne(room => room.HostUser)
            .WithMany()
            .HasForeignKey(room => room.HostUserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class WatchRoomParticipantConfiguration : IEntityTypeConfiguration<WatchRoomParticipant>
{
    public void Configure(EntityTypeBuilder<WatchRoomParticipant> builder)
    {
        builder.ToTable("watch_room_participants", table =>
            table.HasCheckConstraint("CK_watch_room_participants_slot", "\"Slot\" BETWEEN 0 AND 3"));
        builder.HasKey(participant => participant.Id);
        builder.Property(participant => participant.Id).ValueGeneratedNever();
        builder.Property(participant => participant.KeyHash).HasMaxLength(128).IsRequired();
        builder.Property(participant => participant.DisplayName).HasMaxLength(40).IsRequired();
        builder.Property(participant => participant.ProviderIds).IsRequired();
        builder.HasIndex(participant => new { participant.RoomId, participant.Slot }).IsUnique();
        builder.HasIndex(participant => new { participant.RoomId, participant.KeyHash }).IsUnique();
        builder.HasIndex(participant => new { participant.RoomId, participant.UserId })
            .IsUnique()
            .HasFilter("\"UserId\" IS NOT NULL");
        builder.HasIndex(participant => participant.UserId);
        builder.HasOne(participant => participant.Room)
            .WithMany(room => room.Participants)
            .HasForeignKey(participant => participant.RoomId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(participant => participant.User)
            .WithMany()
            .HasForeignKey(participant => participant.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class WatchRoomCandidateConfiguration : IEntityTypeConfiguration<WatchRoomCandidate>
{
    public void Configure(EntityTypeBuilder<WatchRoomCandidate> builder)
    {
        builder.ToTable("watch_room_candidates");
        builder.HasKey(candidate => new { candidate.RoomId, candidate.Position });
        builder.Property(candidate => candidate.Position).ValueGeneratedNever();
        builder.Property(candidate => candidate.Title).HasMaxLength(300).IsRequired();
        builder.Property(candidate => candidate.PosterUrl).HasMaxLength(500);
        builder.Property(candidate => candidate.Overview).HasMaxLength(600);
        builder.Property(candidate => candidate.VoteAverage).HasPrecision(4, 2);
        builder.HasOne(candidate => candidate.Room)
            .WithMany(room => room.Candidates)
            .HasForeignKey(candidate => candidate.RoomId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class WatchRoomVoteConfiguration : IEntityTypeConfiguration<WatchRoomVote>
{
    public void Configure(EntityTypeBuilder<WatchRoomVote> builder)
    {
        builder.ToTable("watch_room_votes");
        builder.HasKey(vote => new { vote.ParticipantId, vote.Position });
        builder.Property(vote => vote.Position).ValueGeneratedNever();
        builder.HasOne(vote => vote.Participant)
            .WithMany(participant => participant.Votes)
            .HasForeignKey(vote => vote.ParticipantId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
