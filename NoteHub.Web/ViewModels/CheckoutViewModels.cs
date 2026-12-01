using System.ComponentModel.DataAnnotations;

namespace NoteHub.Web.ViewModels;

public sealed class CheckoutViewModel
{
    public Guid PurchaseId { get; set; }
    public string? RazorpayOrderId { get; set; }
    public string RazorpayKeyId { get; set; } = "";
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "INR";
    public string Description { get; set; } = "";
    [Required]
    public Guid? NoteId { get; set; }
    public Guid? PackageId { get; set; }
}
