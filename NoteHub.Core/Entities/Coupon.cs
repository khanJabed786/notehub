namespace NoteHub.Core.Entities;

public sealed class Coupon
{
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal? MaximumDiscountAmount { get; set; }
    public DateTime? StartsAtUtc { get; set; }
    public DateTime? EndsAtUtc { get; set; }
    public int? MaxUses { get; set; }
    public int UsedCount { get; set; }
    public bool IsActive { get; set; } = true;
}
