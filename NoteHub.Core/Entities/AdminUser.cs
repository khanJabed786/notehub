namespace NoteHub.Core.Entities;

public sealed class AdminUser
{
    public Guid Id { get; set; }
    public required string IdentityUserId { get; set; }
    public required string DisplayName { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}
