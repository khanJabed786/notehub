namespace NoteHub.Core.Entities;

public sealed class PackageEntitlement
{
    public Guid Id { get; set; }
    public Guid PurchaseId { get; set; }
    public Guid PackageId { get; set; }
    public required string AccessTokenHash { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public Purchase Purchase { get; set; } = null!;
    public Package Package { get; set; } = null!;
}
