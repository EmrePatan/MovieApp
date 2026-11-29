using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MovieApp.Domain.Entities;

namespace MovieApp.Infrastructure.Persistence.Configurations;

internal sealed class SyntheticSocialPersonaConfiguration : IEntityTypeConfiguration<SyntheticSocialPersona>
{
    public void Configure(EntityTypeBuilder<SyntheticSocialPersona> builder)
    {
        builder.ToTable("synthetic_social_personas");
        builder.HasKey(persona => persona.UserId);
        builder.Property(persona => persona.UserId).ValueGeneratedNever();
        builder.Property(persona => persona.Locale).IsRequired().HasMaxLength(10);
        builder.Property(persona => persona.Tone).IsRequired().HasMaxLength(32);
        builder.Property(persona => persona.RegisterBias).IsRequired().HasMaxLength(32);
        builder.Property(persona => persona.GenreLane).IsRequired().HasMaxLength(32);
        builder.Property(persona => persona.ActiveHourStartUtc).IsRequired();
        builder.Property(persona => persona.ActiveHourEndUtc).IsRequired();
        builder.Property(persona => persona.IsLurker).IsRequired();
        builder.Property(persona => persona.CreatedAt).IsRequired();
        builder.Property(persona => persona.UpdatedAt).IsRequired();

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(persona => persona.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(persona => persona.IsLurker);
    }
}
