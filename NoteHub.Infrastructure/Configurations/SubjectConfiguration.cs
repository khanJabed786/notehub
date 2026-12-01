using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NoteHub.Core.Entities;

namespace NoteHub.Infrastructure.Configurations;

public sealed class SubjectConfiguration : IEntityTypeConfiguration<Subject>
{
    public void Configure(EntityTypeBuilder<Subject> builder)
    {
        builder.ToTable("Subjects");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Slug).HasMaxLength(150).IsRequired();
        builder.HasIndex(x => new { x.BranchId, x.SemesterId, x.Slug }).IsUnique();
        builder.HasOne(x => x.Branch).WithMany(x => x.Subjects)
            .HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Semester).WithMany(x => x.Subjects)
            .HasForeignKey(x => x.SemesterId).OnDelete(DeleteBehavior.Restrict);
    }
}
