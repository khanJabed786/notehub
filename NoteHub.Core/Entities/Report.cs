namespace NoteHub.Core.Entities;

public sealed class Report
{
    public Guid Id { get; set; }
    public required string ReportType { get; set; }
    public required string ParametersJson { get; set; }
    public required string GeneratedByUserId { get; set; }
    public DateTime GeneratedAtUtc { get; set; }
}
