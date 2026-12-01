namespace NoteHub.Core.Entities;

public sealed class AuditLog
{
    public Guid Id { get; set; }
    public string? AdminUserId { get; set; }
    public string Actor { get; set; } = "System";
    public required string Action { get; set; }
    public string? EntityType { get; set; }
    public string? EntityId { get; set; }
    public string? Details { get; set; }
    public required string IpAddress { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
