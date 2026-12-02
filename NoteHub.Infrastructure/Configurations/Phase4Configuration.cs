using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NoteHub.Core.Entities;

namespace NoteHub.Infrastructure.Configurations;

public sealed class AnonymousSubmissionConfiguration : IEntityTypeConfiguration<AnonymousSubmission>
{
    public void Configure(EntityTypeBuilder<AnonymousSubmission> builder)
    {
        builder.ToTable("AnonymousSubmissions");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ReferenceNumber).HasMaxLength(20).IsRequired();
        builder.Property(x => x.StatusLookupTokenHash).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Sha256).HasMaxLength(64);
        builder.Property(x => x.QuarantinePdfPath).HasMaxLength(500);
        builder.Property(x => x.OriginalFileName).HasMaxLength(255);
        builder.HasIndex(x => x.ReferenceNumber).IsUnique();
        builder.HasIndex(x => x.StatusLookupTokenHash).IsUnique();
        builder.HasIndex(x => x.Sha256);
        builder.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Semester).WithMany().HasForeignKey(x => x.SemesterId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class AnonymousSubmissionAttachmentConfiguration : IEntityTypeConfiguration<AnonymousSubmissionAttachment>
{
    public void Configure(EntityTypeBuilder<AnonymousSubmissionAttachment> builder)
    {
        builder.ToTable("AnonymousSubmissionAttachments");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.OriginalFileName).HasMaxLength(255).IsRequired();
        builder.Property(x => x.ContentType).HasMaxLength(150).IsRequired();
        builder.Property(x => x.StoredPath).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Sha256).HasMaxLength(64).IsRequired();
        builder.HasIndex(x => new { x.SubmissionId, x.SortOrder });
        builder.HasIndex(x => x.Sha256);
        builder.HasOne(x => x.Submission).WithMany(x => x.Attachments)
            .HasForeignKey(x => x.SubmissionId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class UploadBatchConfiguration : IEntityTypeConfiguration<UploadBatch>
{
    public void Configure(EntityTypeBuilder<UploadBatch> builder)
    {
        builder.ToTable("UploadBatches");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.UploadedByUserId).HasMaxLength(450).IsRequired();
        builder.HasIndex(x => x.CreatedAtUtc);
    }
}

public sealed class UploadBatchItemConfiguration : IEntityTypeConfiguration<UploadBatchItem>
{
    public void Configure(EntityTypeBuilder<UploadBatchItem> builder)
    {
        builder.ToTable("UploadBatchItems");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.FileName).HasMaxLength(255).IsRequired();
        builder.Property(x => x.ErrorMessage).HasMaxLength(2000);
        builder.HasIndex(x => new { x.BatchId, x.Status });
        builder.HasOne(x => x.Batch).WithMany(x => x.Items).HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Cascade);
    }
}
