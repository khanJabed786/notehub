namespace NoteHub.Core.Entities;

public sealed class AdSetting
{
    public Guid Id { get; set; }
    public required string Placement { get; set; }
    public bool IsEnabled { get; set; }
    public string? AdUnitId { get; set; }
    public string? PublisherId { get; set; }
    public string? AdsTxtContent { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}
