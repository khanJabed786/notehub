using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NoteHub.Core.Entities;

namespace NoteHub.Infrastructure.Configurations;

public sealed class CouponConfiguration : IEntityTypeConfiguration<Coupon>
{
    public void Configure(EntityTypeBuilder<Coupon> builder)
    {
        builder.ToTable("Coupons");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(50).IsRequired();
        builder.Property(x => x.DiscountPercent).HasPrecision(5, 2);
        builder.Property(x => x.MaximumDiscountAmount).HasPrecision(10, 2);
        builder.HasIndex(x => x.Code).IsUnique();
    }
}

public sealed class AdSettingConfiguration : IEntityTypeConfiguration<AdSetting>
{
    public void Configure(EntityTypeBuilder<AdSetting> builder)
    {
        builder.ToTable("AdSettings");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Placement).HasMaxLength(100).IsRequired();
        builder.Property(x => x.PublisherId).HasMaxLength(100);
        builder.Property(x => x.AdUnitId).HasMaxLength(100);
        builder.HasIndex(x => x.Placement).IsUnique();
    }
}

public sealed class SiteSettingConfiguration : IEntityTypeConfiguration<SiteSetting>
{
    public void Configure(EntityTypeBuilder<SiteSetting> builder)
    {
        builder.ToTable("SiteSettings");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Key).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Value).HasMaxLength(4000).IsRequired();
        builder.HasIndex(x => x.Key).IsUnique();
    }
}

public sealed class DownloadLogConfiguration : IEntityTypeConfiguration<DownloadLog>
{
    public void Configure(EntityTypeBuilder<DownloadLog> builder)
    {
        builder.ToTable("DownloadLogs");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.AnonymousSessionIdHash).HasMaxLength(64).IsRequired();
        builder.Property(x => x.IpAddressHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(x => x.DownloadedAtUtc);
    }
}

public sealed class ReportConfiguration : IEntityTypeConfiguration<Report>
{
    public void Configure(EntityTypeBuilder<Report> builder)
    {
        builder.ToTable("Reports");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ReportType).HasMaxLength(100).IsRequired();
        builder.Property(x => x.GeneratedByUserId).HasMaxLength(450).IsRequired();
        builder.HasIndex(x => x.GeneratedAtUtc);
    }
}
