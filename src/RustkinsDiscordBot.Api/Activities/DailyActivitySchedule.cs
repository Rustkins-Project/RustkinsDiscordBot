namespace RustkinsDiscordBot.Api.Activities;

public static class DailyActivitySchedule
{
    public static DateTimeOffset Next(DateTimeOffset now, TimeOnly localTime, TimeZoneInfo timeZone)
    {
        var localNow = TimeZoneInfo.ConvertTime(now, timeZone);
        var localCandidate = DateTime.SpecifyKind(
            localNow.Date.Add(localTime.ToTimeSpan()),
            DateTimeKind.Unspecified
        );
        if (localCandidate <= localNow.DateTime)
            localCandidate = localCandidate.AddDays(1);
        while (timeZone.IsInvalidTime(localCandidate))
            localCandidate = localCandidate.AddMinutes(1);
        return TimeZoneInfo.ConvertTimeToUtc(localCandidate, timeZone);
    }

    public static DateTimeOffset StartOfDay(DateOnly date, TimeZoneInfo timeZone)
    {
        var localStart = DateTime.SpecifyKind(
            date.ToDateTime(TimeOnly.MinValue),
            DateTimeKind.Unspecified
        );
        while (timeZone.IsInvalidTime(localStart))
            localStart = localStart.AddMinutes(1);
        return TimeZoneInfo.ConvertTimeToUtc(localStart, timeZone);
    }
}
