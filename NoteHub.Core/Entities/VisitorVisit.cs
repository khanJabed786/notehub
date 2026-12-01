namespace NoteHub.Core.Entities;

public sealed class VisitorVisit
{
    public Guid Id { get; set; }
    public required string VisitorIdHash { get; set; }
    public required string Path { get; set; }
    public DateTime VisitedAtUtc { get; set; }
}
