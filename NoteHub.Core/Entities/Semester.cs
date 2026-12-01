namespace NoteHub.Core.Entities;

public sealed class Semester
{
    public Guid Id { get; set; }
    public Guid BranchId { get; set; }
    public int Number { get; set; }
    public required string Name { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    public Branch Branch { get; set; } = null!;
    public ICollection<Subject> Subjects { get; } = new List<Subject>();
}
