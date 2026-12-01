namespace NoteHub.Core.Entities;

public sealed class PaymentTransaction
{
    public Guid Id { get; set; }
    public Guid PurchaseId { get; set; }
    public required string ProviderEventId { get; set; }
    public required string EventType { get; set; }
    public required string PayloadHash { get; set; }
    public bool SignatureValid { get; set; }
    public DateTime ProcessedAtUtc { get; set; }
    public Purchase Purchase { get; set; } = null!;
}
