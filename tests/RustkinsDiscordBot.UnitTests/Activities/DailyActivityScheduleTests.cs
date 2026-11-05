using RustkinsDiscordBot.Api.Activities;

namespace RustkinsDiscordBot.UnitTests;

public sealed class DailyActivityScheduleTests
{
    [Fact]
    public void Schedule_UsesConfiguredParisLocalTimeAcrossDaylightSavingTime()
    {
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Paris");

        var winter = DailyActivitySchedule.Next(
            new DateTimeOffset(2026, 11, 4, 7, 30, 0, TimeSpan.Zero),
            new TimeOnly(9, 0),
            timeZone
        );
        var summer = DailyActivitySchedule.Next(
            new DateTimeOffset(2026, 7, 4, 6, 30, 0, TimeSpan.Zero),
            new TimeOnly(9, 0),
            timeZone
        );

        Assert.Equal(new DateTimeOffset(2026, 11, 4, 8, 0, 0, TimeSpan.Zero), winter);
        Assert.Equal(new DateTimeOffset(2026, 7, 4, 7, 0, 0, TimeSpan.Zero), summer);
        Assert.Equal(
            new DateTimeOffset(2026, 11, 3, 23, 0, 0, TimeSpan.Zero),
            DailyActivitySchedule.StartOfDay(new DateOnly(2026, 11, 4), timeZone)
        );
        Assert.Equal(
            new DateTimeOffset(2026, 11, 4, 9, 0, 0, TimeSpan.FromHours(1)),
            DailyActivitySchedule.AtLocalTime(
                new DateOnly(2026, 11, 4),
                new TimeOnly(9, 0),
                timeZone
            )
        );
        Assert.Equal(
            new DateTimeOffset(2026, 7, 4, 9, 0, 0, TimeSpan.FromHours(2)),
            DailyActivitySchedule.AtLocalTime(
                new DateOnly(2026, 7, 4),
                new TimeOnly(9, 0),
                timeZone
            )
        );
        var springStart = DailyActivitySchedule.AtLocalTime(
            new DateOnly(2026, 3, 28),
            new TimeOnly(9, 0),
            timeZone
        );
        var springEnd = DailyActivitySchedule.AtLocalTime(
            new DateOnly(2026, 3, 29),
            new TimeOnly(9, 0),
            timeZone
        );
        var autumnStart = DailyActivitySchedule.AtLocalTime(
            new DateOnly(2026, 10, 24),
            new TimeOnly(9, 0),
            timeZone
        );
        var autumnEnd = DailyActivitySchedule.AtLocalTime(
            new DateOnly(2026, 10, 25),
            new TimeOnly(9, 0),
            timeZone
        );
        Assert.Equal(TimeSpan.FromHours(23), springEnd - springStart);
        Assert.Equal(TimeSpan.FromHours(25), autumnEnd - autumnStart);

        var hostIndependentTimeZone = TimeZoneInfo.CreateCustomTimeZone(
            "Host-independent test zone",
            TimeSpan.FromMinutes(345),
            "Host-independent test zone",
            "Host-independent test zone"
        );
        Assert.Equal(
            new DateTimeOffset(2026, 11, 4, 9, 0, 0, TimeSpan.FromMinutes(345)),
            DailyActivitySchedule.AtLocalTime(
                new DateOnly(2026, 11, 4),
                new TimeOnly(9, 0),
                hostIndependentTimeZone
            )
        );
    }
}
