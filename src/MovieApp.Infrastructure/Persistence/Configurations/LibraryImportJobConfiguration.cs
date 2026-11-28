using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MovieApp.Domain.Entities;

namespace MovieApp.Infrastructure.Persistence.Configurations;

internal sealed class LibraryImportJobConfiguration : IEntityTypeConfiguration<LibraryImportJob>
{
    public void Configure(EntityTypeBuilder<LibraryImportJob> builder)
    {
        builder.ToTable("library_import_jobs");

        builder.HasKey(job => job.Id);

        builder.Property(job => job.Id)
            .ValueGeneratedNever();

        builder.Property(job => job.Status)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(job => job.Language)
            .IsRequired()
            .HasMaxLength(10);

        builder.HasOne(job => job.User)
            .WithMany()
            .HasForeignKey(job => job.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(job => job.UserId)
            .IsUnique();

        builder.HasIndex(job => new { job.Status, job.UpdatedAtUtc });
    }
}

internal sealed class LibraryImportRowConfiguration : IEntityTypeConfiguration<LibraryImportRow>
{
    public void Configure(EntityTypeBuilder<LibraryImportRow> builder)
    {
        builder.ToTable("library_import_rows");

        builder.HasKey(row => row.Id);

        builder.Property(row => row.Id)
            .ValueGeneratedNever();

        builder.Property(row => row.Status)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(row => row.ItemJson)
            .IsRequired();

        builder.HasOne(row => row.Job)
            .WithMany(job => job.Rows)
            .HasForeignKey(row => row.JobId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(row => new { row.JobId, row.Status, row.Position });
    }
}
