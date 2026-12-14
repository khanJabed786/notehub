using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using NoteHub.Core.Entities;

namespace NoteHub.Infrastructure.Data;

public sealed class NoteHubDbContext(DbContextOptions<NoteHubDbContext> options)
    : IdentityDbContext<IdentityUser, IdentityRole, string>(options), IDataProtectionKeyContext
{
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Semester> Semesters => Set<Semester>();
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<Note> Notes => Set<Note>();
    public DbSet<NoteAttachment> NoteAttachments => Set<NoteAttachment>();
    public DbSet<AdminUser> AdminUsers => Set<AdminUser>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<AnonymousSubmission> AnonymousSubmissions => Set<AnonymousSubmission>();
    public DbSet<AnonymousSubmissionAttachment> AnonymousSubmissionAttachments => Set<AnonymousSubmissionAttachment>();
    public DbSet<UploadBatch> UploadBatches => Set<UploadBatch>();
    public DbSet<UploadBatchItem> UploadBatchItems => Set<UploadBatchItem>();
    public DbSet<ReadingSession> ReadingSessions => Set<ReadingSession>();
    public DbSet<Package> Packages => Set<Package>();
    public DbSet<PackageNote> PackageNotes => Set<PackageNote>();
    public DbSet<Purchase> Purchases => Set<Purchase>();
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();
    public DbSet<DownloadEntitlement> DownloadEntitlements => Set<DownloadEntitlement>();
    public DbSet<SolutionEntitlement> SolutionEntitlements => Set<SolutionEntitlement>();
    public DbSet<PackageEntitlement> PackageEntitlements => Set<PackageEntitlement>();
    public DbSet<DownloadLog> DownloadLogs => Set<DownloadLog>();
    public DbSet<Coupon> Coupons => Set<Coupon>();
    public DbSet<AdSetting> AdSettings => Set<AdSetting>();
    public DbSet<SiteSetting> SiteSettings => Set<SiteSetting>();
    public DbSet<Report> Reports => Set<Report>();
    public DbSet<VisitorVisit> VisitorVisits => Set<VisitorVisit>();
    public DbSet<Feedback> Feedback => Set<Feedback>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NoteHubDbContext).Assembly);

        var createdAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var branches = new[]
        {
            new Branch { Id = Guid.Parse("10000000-0000-0000-0000-000000000001"), Name = "Computer Engineering", Slug = "computer-engineering", ShortDescription = "Computer engineering notes", DisplayOrder = 1, IsActive = true, CreatedAtUtc = createdAt, UpdatedAtUtc = createdAt },
            new Branch { Id = Guid.Parse("10000000-0000-0000-0000-000000000002"), Name = "CSE", Slug = "cse", ShortDescription = "Computer Science and Engineering notes", DisplayOrder = 2, IsActive = true, CreatedAtUtc = createdAt, UpdatedAtUtc = createdAt },
            new Branch { Id = Guid.Parse("10000000-0000-0000-0000-000000000003"), Name = "CSE AIML", Slug = "cse-aiml", ShortDescription = "AI and machine learning notes", DisplayOrder = 3, IsActive = true, CreatedAtUtc = createdAt, UpdatedAtUtc = createdAt },
            new Branch { Id = Guid.Parse("10000000-0000-0000-0000-000000000004"), Name = "Information Technology", Slug = "information-technology", ShortDescription = "Information Technology notes", DisplayOrder = 4, IsActive = true, CreatedAtUtc = createdAt, UpdatedAtUtc = createdAt },
            new Branch { Id = Guid.Parse("10000000-0000-0000-0000-000000000005"), Name = "Mechanical", Slug = "mechanical", ShortDescription = "Mechanical engineering notes", DisplayOrder = 5, IsActive = true, CreatedAtUtc = createdAt, UpdatedAtUtc = createdAt },
            new Branch { Id = Guid.Parse("10000000-0000-0000-0000-000000000006"), Name = "Civil", Slug = "civil", ShortDescription = "Civil engineering notes", DisplayOrder = 6, IsActive = true, CreatedAtUtc = createdAt, UpdatedAtUtc = createdAt },
            new Branch { Id = Guid.Parse("10000000-0000-0000-0000-000000000007"), Name = "Electrical", Slug = "electrical", ShortDescription = "Electrical engineering notes", DisplayOrder = 7, IsActive = true, CreatedAtUtc = createdAt, UpdatedAtUtc = createdAt },
            new Branch { Id = Guid.Parse("10000000-0000-0000-0000-000000000008"), Name = "Electronics and Telecommunication", Slug = "electronics-and-telecommunication", ShortDescription = "ENTC engineering notes", DisplayOrder = 8, IsActive = true, CreatedAtUtc = createdAt, UpdatedAtUtc = createdAt }
        };
        modelBuilder.Entity<Branch>().HasData(branches);

        var semesters = new List<Semester>();
        for (var branchIndex = 1; branchIndex <= branches.Length; branchIndex++)
        {
            var branch = branches[branchIndex - 1];
            for (var number = 1; number <= 8; number++)
            {
                semesters.Add(new Semester
                {
                    Id = Guid.Parse($"20000000-0000-{branchIndex:X4}-0000-{number:X12}"),
                    BranchId = branch.Id,
                    Number = number,
                    Name = $"Semester {number}",
                    IsActive = true,
                    CreatedAtUtc = createdAt,
                    UpdatedAtUtc = createdAt
                });
            }
        }
        modelBuilder.Entity<Semester>().HasData(semesters);
    }
}
