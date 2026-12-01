using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NoteHub.Core.Entities;

namespace NoteHub.Infrastructure.Configurations;

public sealed class ReadingSessionConfiguration : IEntityTypeConfiguration<ReadingSession>
{
    public void Configure(EntityTypeBuilder<ReadingSession> builder)
    {
        builder.ToTable("ReadingSessions");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.AnonymousSessionIdHash).HasMaxLength(64).IsRequired();
        builder.Property(x => x.IpAddressHash).HasMaxLength(64);
        builder.Property(x => x.Route).HasMaxLength(500).IsRequired();
        builder.HasIndex(x => x.StartedAtUtc);
        builder.HasIndex(x => x.NoteId);
        builder.HasOne(x => x.Note).WithMany().HasForeignKey(x => x.NoteId).OnDelete(DeleteBehavior.SetNull);
    }
}
