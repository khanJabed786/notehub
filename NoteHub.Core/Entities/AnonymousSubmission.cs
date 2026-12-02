namespace NoteHub.Core.Entities;

public enum SubmissionStatus
{
    Pending,
    Approved,
    Rejected
}

public sealed class AnonymousSubmission
{
    public Guid Id { get; set; }
    public required string ReferenceNumber { get; set; }
    public required string StatusLookupTokenHash { get; set; }
    public string? ContributorName { get; set; }
    public string? Email { get; set; }
    public required string Title { get; set; }
    public Guid BranchId { get; set; }
    public Guid SemesterId { get; set; }
    public Guid SubjectId { get; set; }
    public string? Description { get; set; }
    public string? QuarantinePdfPath { get; set; }
    public string? OriginalFileName { get; set; }
    public string? Sha256 { get; set; }
    public long PdfSizeBytes { get; set; }
    public SubmissionStatus Status { get; set; } = SubmissionStatus.Pending;
    public bool CopyrightConfirmed { get; set; }
    public bool TermsAccepted { get; set; }
    public string? RejectionReason { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public Branch Branch { get; set; } = null!;
    public Semester Semester { get; set; } = null!;
    public Subject Subject { get; set; } = null!;
    public ICollection<AnonymousSubmissionAttachment> Attachments { get; set; } = new List<AnonymousSubmissionAttachment>();
}
