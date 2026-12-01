namespace NoteHub.Core.Entities;

public sealed class PackageNote
{
    public Guid PackageId { get; set; }
    public Guid NoteId { get; set; }
    public Package Package { get; set; } = null!;
    public Note Note { get; set; } = null!;
}
