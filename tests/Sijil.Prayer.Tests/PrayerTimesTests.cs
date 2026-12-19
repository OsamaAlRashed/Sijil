using Sijil.Prayer.Calculation;
using Sijil.Prayer.Enums;
using Sijil.Prayer.Options;
using Sijil.Tests.Shared;

namespace Sijil.Prayer.Tests;

public class PrayerTimesTests
{
    /// <summary>
    /// Reference values from the published Dubai (IACAD) timetable.
    /// </summary>
    [Theory]
    [InlineData("2026-11-02", "05:08", "06:23", "12:05", "15:15", "17:41", "18:56")]
    [InlineData("2026-06-01", "04:00", "05:25", "12:19", "15:41", "19:08", "20:33")]
    public void GetTimes_ShouldMatchTheDubaiTimetable_WithinOneMinute(
        string date, string fajr, string sunrise, string dhuhr, string asr, string maghrib, string isha)
    {
        // Arrange
        var sut = new AstronomicalPrayerTimesProvider(
            new StaticOptionsMonitor<PrayerOptions>(new PrayerOptions { Method = CalculationMethod.Dubai }),
            new FakeDateTimeProvider(DateTimeOffset.Now));

        // Act
        var day = sut.GetTimes(DateOnly.Parse(date)).Value!;

        // Assert
        AssertClose(fajr, day.Fajr);
        AssertClose(sunrise, day.Sunrise);
        AssertClose(dhuhr, day.Dhuhr);
        AssertClose(asr, day.Asr);
        AssertClose(maghrib, day.Maghrib);
        AssertClose(isha, day.Isha);
    }

    [Fact]
    public void GetTimes_ShouldApplyTheUsersMinuteAdjustments()
    {
        var options = new PrayerOptions();
        var clock = new FakeDateTimeProvider(DateTimeOffset.Now);
        var date = new DateOnly(2026, 12, 19);

        var before = new AstronomicalPrayerTimesProvider(new StaticOptionsMonitor<PrayerOptions>(options), clock).GetTimes(date).Value!;
        options.MinuteAdjustments[PrayerName.Maghrib] = 2;
        var after = new AstronomicalPrayerTimesProvider(new StaticOptionsMonitor<PrayerOptions>(options), clock).GetTimes(date).Value!;

        Assert.Equal(before.Maghrib.AddMinutes(2), after.Maghrib);
    }

    private static void AssertClose(string expected, DateTimeOffset actual)
    {
        var difference = Math.Abs((TimeOnly.FromTimeSpan(actual.TimeOfDay) - TimeOnly.Parse(expected)).TotalMinutes);
        Assert.True(difference <= 1, $"Expected about {expected}, got {actual:HH:mm}.");
    }
}
