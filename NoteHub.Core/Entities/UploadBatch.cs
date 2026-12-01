namespace NoteHub.Core.Entities;

public sealed class UploadBatch
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string UploadedByUserId { get; set; }
    public int TotalItems { get; set; }
    public int CompletedItems { get; set; }
    public int FailedItems { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public ICollection<UploadBatchItem> Items { get; } = new List<UploadBatchItem>();
}
