namespace NoteHub.Core.Entities;

public enum UploadBatchItemStatus
{
    Pending,
    Processing,
    Succeeded,
    Failed,
    Duplicate
}

public sealed class UploadBatchItem
{
    public Guid Id { get; set; }
    public Guid BatchId { get; set; }
    public required string FileName { get; set; }
    public string? Title { get; set; }
    public string? ErrorMessage { get; set; }
    public UploadBatchItemStatus Status { get; set; } = UploadBatchItemStatus.Pending;
    public Guid? NoteId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public UploadBatch Batch { get; set; } = null!;
}
