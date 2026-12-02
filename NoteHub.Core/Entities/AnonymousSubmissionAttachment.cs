namespace NoteHub.Core.Entities;

public sealed class AnonymousSubmissionAttachment
{
    public Guid Id { get; set; }
    public Guid SubmissionId { get; set; }
    public required string OriginalFileName { get; set; }
    public required string ContentType { get; set; }
    public required string StoredPath { get; set; }
    public required string Sha256 { get; set; }
    public long SizeBytes { get; set; }
    public int SortOrder { get; set; }
    public bool IsPrimaryPdf { get; set; }
    public AnonymousSubmission Submission { get; set; } = null!;
}
