using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NoteHub.Core.Entities;

namespace NoteHub.Infrastructure.Configurations;

public sealed class VisitorVisitConfiguration : IEntityTypeConfiguration<VisitorVisit>
{
    public void Configure(EntityTypeBuilder<VisitorVisit> builder)
    {
        builder.ToTable("VisitorVisits");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.VisitorIdHash).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Path).HasMaxLength(500).IsRequired();
        builder.HasIndex(x => x.VisitedAtUtc);
        builder.HasIndex(x => x.VisitorIdHash);
    }
}
