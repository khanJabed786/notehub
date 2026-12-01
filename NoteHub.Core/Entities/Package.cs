namespace NoteHub.Core.Entities;

public sealed class Package
{
    public Guid Id { get; set; }
    public required string Title { get; set; }
    public Guid BranchId { get; set; }
    public Guid SemesterId { get; set; }
    public string? Description { get; set; }
    public string? CoverImagePath { get; set; }
    public decimal OriginalPrice { get; set; }
    public decimal DiscountedPrice { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public Branch Branch { get; set; } = null!;
    public Semester Semester { get; set; } = null!;
    public ICollection<PackageNote> PackageNotes { get; } = new List<PackageNote>();
}
