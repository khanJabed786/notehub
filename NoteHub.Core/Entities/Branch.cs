namespace NoteHub.Core.Entities;

public sealed class Branch
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string Slug { get; set; }
    public string? ShortDescription { get; set; }
    public bool IsActive { get; set; } = true;
    public int DisplayOrder { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    public ICollection<Semester> Semesters { get; } = new List<Semester>();
    public ICollection<Subject> Subjects { get; } = new List<Subject>();
}
