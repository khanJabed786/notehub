namespace NoteHub.Web.ViewModels;

public sealed record AdminStorageUsageRow(string Uploader, int FileCount, long SizeBytes);
