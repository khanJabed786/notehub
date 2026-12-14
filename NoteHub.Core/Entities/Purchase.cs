namespace NoteHub.Core.Entities;

public enum PurchaseStatus
{
    Pending,
    Paid,
    Failed,
    Refunded
}

public sealed class Purchase
{
    public Guid Id { get; set; }
    public Guid? NoteId { get; set; }
    public Guid? PackageId { get; set; }
    public bool IsSolutionPurchase { get; set; }
    public PurchaseStatus Status { get; set; } = PurchaseStatus.Pending;
    public decimal Amount { get; set; }
    public decimal BaseAmount { get; set; }
    public decimal PlatformFee { get; set; }
    public string Currency { get; set; } = "INR";
    public string PaymentMethod { get; set; } = "Razorpay";
    public string? PaymentReference { get; set; }
    public string? BuyerEmail { get; set; }
    public required string BuyerTokenHash { get; set; }
    public required string RazorpayOrderId { get; set; }
    public string? RazorpayPaymentId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? PaidAtUtc { get; set; }
    public Note? Note { get; set; }
    public Package? Package { get; set; }
}
