namespace NoteHub.Web;

public static class IndiaTime
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone(
        "India Standard Time",
        TimeSpan.FromMinutes(330),
        "India Standard Time",
        "India Standard Time");

    public static DateTime ToIndiaTime(DateTime utcDateTime) =>
        TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(utcDateTime, DateTimeKind.Utc),
            Zone);
}
