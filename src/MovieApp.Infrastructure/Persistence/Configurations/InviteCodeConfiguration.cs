using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MovieApp.Domain.Entities;

namespace MovieApp.Infrastructure.Persistence.Configurations;

internal sealed class InviteCodeConfiguration : IEntityTypeConfiguration<InviteCode>
{
    public void Configure(EntityTypeBuilder<InviteCode> builder)
    {
        builder.ToTable("invite_codes");
        builder.HasKey(code => code.Id);
        builder.Property(code => code.Id).ValueGeneratedNever();
        builder.Property(code => code.Code).HasMaxLength(InviteCode.CodeLength).IsRequired();
        builder.Property(code => code.Kind).HasConversion<int>().IsRequired();
        builder.Property(code => code.Target).HasMaxLength(200).IsRequired();
        builder.HasIndex(code => code.Code).IsUnique();
        builder.HasIndex(code => new { code.InviterUserId, code.Kind, code.Target });
        builder.HasIndex(code => code.ExpiresAtUtc);
        builder.HasOne(code => code.InviterUser)
            .WithMany()
            .HasForeignKey(code => code.InviterUserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class InviteCodeClaimConfiguration : IEntityTypeConfiguration<InviteCodeClaim>
{
    public void Configure(EntityTypeBuilder<InviteCodeClaim> builder)
    {
        builder.ToTable("invite_code_claims");
        builder.HasKey(claim => new { claim.InviteCodeId, claim.UserId });
        builder.HasIndex(claim => claim.UserId);
        builder.HasOne(claim => claim.InviteCode)
            .WithMany(code => code.Claims)
            .HasForeignKey(claim => claim.InviteCodeId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(claim => claim.User)
            .WithMany()
            .HasForeignKey(claim => claim.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
