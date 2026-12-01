namespace NoteHub.Core.Entities;

public sealed class Feedback
{
    public Guid Id { get; set; }
    public required string Category { get; set; }
    public required string Message { get; set; }
    public required string Email { get; set; }
    public string Status { get; set; } = "New";
    public DateTime CreatedAtUtc { get; set; }
}
