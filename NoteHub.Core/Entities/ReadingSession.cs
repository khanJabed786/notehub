namespace NoteHub.Core.Entities;

public sealed class ReadingSession
{
    public Guid Id { get; set; }
    public Guid? NoteId { get; set; }
    public required string AnonymousSessionIdHash { get; set; }
    public string? IpAddressHash { get; set; }
    public required string Route { get; set; }
    public DateTime StartedAtUtc { get; set; }
    public DateTime? LastSeenAtUtc { get; set; }
    public Note? Note { get; set; }
}
