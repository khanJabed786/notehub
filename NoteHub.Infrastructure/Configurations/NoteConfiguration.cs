using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NoteHub.Core.Entities;

namespace NoteHub.Infrastructure.Configurations;

public sealed class NoteConfiguration : IEntityTypeConfiguration<Note>
{
    public void Configure(EntityTypeBuilder<Note> builder)
    {
        builder.ToTable("Notes", table =>
        {
            table.HasCheckConstraint("CK_Notes_DownloadPrice", "\"DownloadPrice\" >= 0");
            table.HasCheckConstraint("CK_Notes_SolutionPrice", "\"SolutionPrice\" >= 0");
            table.HasCheckConstraint("CK_Notes_PublishedRequiresVerification", "NOT \"IsPublished\" OR \"IsVerified\"");
            table.HasCheckConstraint("CK_Notes_PreviousYearQuestionMetadata",
                "NOT \"IsPreviousYearQuestion\" OR (length(trim(\"ExamName\")) > 0 AND \"ExamYear\" BETWEEN 1950 AND 2100)");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(2000);
        builder.Property(x => x.ExamName).HasMaxLength(120);
        builder.Property(x => x.DownloadPrice).HasPrecision(10, 2);
        builder.Property(x => x.SolutionPrice).HasPrecision(10, 2);
        builder.Property(x => x.SolutionVideoUrl).HasMaxLength(500);
        builder.Property(x => x.UpiId).HasMaxLength(100);
        builder.Property(x => x.UpiQrImagePath).HasMaxLength(300);
        builder.Property(x => x.PrivatePdfPath).HasMaxLength(500);
        builder.Property(x => x.CoverImagePath).HasMaxLength(500);
        builder.Property(x => x.Sha256).HasMaxLength(64);
        builder.HasIndex(x => x.Sha256).IsUnique();
        builder.HasIndex(x => x.IsPublished);
        builder.HasIndex(x => x.CreatedAtUtc);
        builder.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Semester).WithMany().HasForeignKey(x => x.SemesterId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
    }

    public sealed class NoteAttachmentConfiguration : IEntityTypeConfiguration<NoteAttachment>
    {
        public void Configure(EntityTypeBuilder<NoteAttachment> builder)
        {
            builder.ToTable("NoteAttachments");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.OriginalFileName).HasMaxLength(255).IsRequired();
            builder.Property(x => x.ContentType).HasMaxLength(150).IsRequired();
            builder.Property(x => x.StoredPath).HasMaxLength(500).IsRequired();
            builder.Property(x => x.Sha256).HasMaxLength(64).IsRequired();
            builder.Property(x => x.UploadedByUserId).HasMaxLength(450);
            builder.HasIndex(x => new { x.NoteId, x.SortOrder });
            builder.HasIndex(x => x.Sha256);
            builder.HasIndex(x => x.UploadedByUserId);
            builder.HasOne(x => x.Note).WithMany(x => x.Attachments)
                .HasForeignKey(x => x.NoteId).OnDelete(DeleteBehavior.Cascade);
        }
    }
}
