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
}
