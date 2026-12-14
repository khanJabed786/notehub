using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NoteHub.Core.Entities;

namespace NoteHub.Infrastructure.Configurations;

public sealed class PackageConfiguration : IEntityTypeConfiguration<Package>
{
    public void Configure(EntityTypeBuilder<Package> builder)
    {
        builder.ToTable("Packages", table => table.HasCheckConstraint("CK_Packages_Prices", "\"OriginalPrice\" >= 0 AND \"DiscountedPrice\" >= 0"));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.OriginalPrice).HasPrecision(10, 2);
        builder.Property(x => x.DiscountedPrice).HasPrecision(10, 2);
        builder.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Semester).WithMany().HasForeignKey(x => x.SemesterId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PackageNoteConfiguration : IEntityTypeConfiguration<PackageNote>
{
    public void Configure(EntityTypeBuilder<PackageNote> builder)
    {
        builder.ToTable("PackageNotes");
        builder.HasKey(x => new { x.PackageId, x.NoteId });
        builder.HasOne(x => x.Package).WithMany(x => x.PackageNotes).HasForeignKey(x => x.PackageId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.Note).WithMany().HasForeignKey(x => x.NoteId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PurchaseConfiguration : IEntityTypeConfiguration<Purchase>
{
    public void Configure(EntityTypeBuilder<Purchase> builder)
    {
        builder.ToTable("Purchases");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Amount).HasPrecision(10, 2);
        builder.Property(x => x.BaseAmount).HasPrecision(10, 2);
        builder.Property(x => x.PlatformFee).HasPrecision(10, 2);
        builder.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        builder.Property(x => x.PaymentMethod).HasMaxLength(20).HasDefaultValue("Razorpay").IsRequired();
        builder.Property(x => x.PaymentReference).HasMaxLength(100);
        builder.Property(x => x.BuyerEmail).HasMaxLength(254);
        builder.Property(x => x.BuyerTokenHash).HasMaxLength(64).IsRequired();
        builder.Property(x => x.RazorpayOrderId).HasMaxLength(100).IsRequired();
        builder.HasIndex(x => x.RazorpayOrderId).IsUnique();
        builder.HasIndex(x => x.PaymentReference).IsUnique().HasFilter("\"PaymentReference\" IS NOT NULL");
        builder.HasIndex(x => x.CreatedAtUtc);
        builder.HasOne(x => x.Note).WithMany().HasForeignKey(x => x.NoteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Package).WithMany().HasForeignKey(x => x.PackageId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class FeedbackConfiguration : IEntityTypeConfiguration<Feedback>
{
    public void Configure(EntityTypeBuilder<Feedback> builder)
    {
        builder.ToTable("Feedback");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Category).HasMaxLength(30).IsRequired();
        builder.Property(x => x.Message).HasMaxLength(3000).IsRequired();
        builder.Property(x => x.Email).HasMaxLength(254).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.HasIndex(x => x.CreatedAtUtc);
        builder.HasIndex(x => x.Status);
    }
}

public sealed class PaymentTransactionConfiguration : IEntityTypeConfiguration<PaymentTransaction>
{
    public void Configure(EntityTypeBuilder<PaymentTransaction> builder)
    {
        builder.ToTable("PaymentTransactions");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ProviderEventId).HasMaxLength(200).IsRequired();
        builder.Property(x => x.EventType).HasMaxLength(100).IsRequired();
        builder.Property(x => x.PayloadHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(x => x.ProviderEventId).IsUnique();
        builder.HasOne(x => x.Purchase).WithMany().HasForeignKey(x => x.PurchaseId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class DownloadEntitlementConfiguration : IEntityTypeConfiguration<DownloadEntitlement>
{
    public void Configure(EntityTypeBuilder<DownloadEntitlement> builder)
    {
        builder.ToTable("DownloadEntitlements");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.AccessTokenHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(x => x.AccessTokenHash).IsUnique();
        builder.HasOne(x => x.Purchase).WithMany().HasForeignKey(x => x.PurchaseId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.Note).WithMany().HasForeignKey(x => x.NoteId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class SolutionEntitlementConfiguration : IEntityTypeConfiguration<SolutionEntitlement>
{
    public void Configure(EntityTypeBuilder<SolutionEntitlement> builder)
    {
        builder.ToTable("SolutionEntitlements");
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => new { x.PurchaseId, x.NoteId }).IsUnique();
        builder.HasOne(x => x.Purchase).WithMany().HasForeignKey(x => x.PurchaseId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.Note).WithMany().HasForeignKey(x => x.NoteId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PackageEntitlementConfiguration : IEntityTypeConfiguration<PackageEntitlement>
{
    public void Configure(EntityTypeBuilder<PackageEntitlement> builder)
    {
        builder.ToTable("PackageEntitlements");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.AccessTokenHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(x => x.AccessTokenHash).IsUnique();
        builder.HasOne(x => x.Purchase).WithMany().HasForeignKey(x => x.PurchaseId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.Package).WithMany().HasForeignKey(x => x.PackageId).OnDelete(DeleteBehavior.Cascade);
    }
}
