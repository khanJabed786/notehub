namespace NoteHub.Core.Entities;

public sealed class DownloadLog
{
    public Guid Id { get; set; }
    public Guid? NoteId { get; set; }
    public Guid? PurchaseId { get; set; }
    public required string AnonymousSessionIdHash { get; set; }
    public required string IpAddressHash { get; set; }
    public DateTime DownloadedAtUtc { get; set; }
}
