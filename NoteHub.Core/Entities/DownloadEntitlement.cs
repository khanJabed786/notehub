namespace NoteHub.Core.Entities;

public sealed class DownloadEntitlement
{
    public Guid Id { get; set; }
    public Guid PurchaseId { get; set; }
    public Guid NoteId { get; set; }
    public required string AccessTokenHash { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public bool Revoked { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public Purchase Purchase { get; set; } = null!;
    public Note Note { get; set; } = null!;
}
