namespace NoteHub.Core.Entities;

public sealed class Subject
{
    public Guid Id { get; set; }
    public Guid BranchId { get; set; }
    public Guid SemesterId { get; set; }
    public required string Name { get; set; }
    public required string Slug { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    public Branch Branch { get; set; } = null!;
    public Semester Semester { get; set; } = null!;
}
