using Microsoft.Extensions.DependencyInjection;
using Sijil.Agenda.Abstractions;
using Sijil.Agenda.Models;
using Sijil.Prayer.Enums;
using Sijil.Tests.Shared;

namespace Sijil.Modules.Tests;

public class AgendaTests
{
    private static readonly DateTimeOffset Now = FakeDateTimeProvider.At(2026, 12, 19, 22, 0);

    private static IAgendaService CreateSut()
        => ModuleHost.Create(Now).Services.GetRequiredService<IAgendaService>();

    [Fact]
    public async Task ScheduleAsync_ShouldFlagMaghrib_AndSuggestStartingAfterIt()
    {
        // Arrange: 17:00–18:00 tomorrow; Maghrib is 17:39.
        var sut = CreateSut();
        var request = new AppointmentRequest("موعد مع أحمد",
            FakeDateTimeProvider.At(2026, 12, 20, 17, 0),
            FakeDateTimeProvider.At(2026, 12, 20, 18, 0),
            Place: "المول");

        // Act
        var outcome = await sut.ScheduleAsync(request);

        // Assert: 17:39 + 20 min = 17:59, rounded up to 18:00.
        var conflict = Assert.Single(outcome.Value!.Conflicts);
        Assert.Equal(PrayerName.Maghrib, conflict.Prayer);
        Assert.Equal(FakeDateTimeProvider.At(2026, 12, 20, 18, 0), conflict.SuggestedStart);
    }

    [Fact]
    public async Task RescheduleAsync_ShouldMoveTheAppointment()
    {
        // Arrange
        var sut = CreateSut();
        var scheduled = await sut.ScheduleAsync(new AppointmentRequest("قهوة",
            FakeDateTimeProvider.At(2026, 12, 20, 17, 0), FakeDateTimeProvider.At(2026, 12, 20, 18, 0)));

        // Act
        await sut.RescheduleAsync(scheduled.Value!.Appointment.Id,
            FakeDateTimeProvider.At(2026, 12, 20, 18, 0), FakeDateTimeProvider.At(2026, 12, 20, 19, 0));
        var day = await sut.GetDayAsync(new DateOnly(2026, 12, 20));

        // Assert
        Assert.Equal(new TimeSpan(18, 0, 0), Assert.Single(day).Start.TimeOfDay);
    }

    [Fact]
    public async Task GetDayAsync_ShouldHideCancelledAppointments()
    {
        var sut = CreateSut();
        var scheduled = await sut.ScheduleAsync(new AppointmentRequest("x",
            FakeDateTimeProvider.At(2026, 12, 20, 10, 0), FakeDateTimeProvider.At(2026, 12, 20, 11, 0)));

        await sut.CancelAsync(scheduled.Value!.Appointment.Id);

        Assert.Empty(await sut.GetDayAsync(new DateOnly(2026, 12, 20)));
    }

    [Fact]
    public async Task ScheduleAsync_ShouldFail_WhenItEndsBeforeItStarts()
    {
        var result = await CreateSut().ScheduleAsync(new AppointmentRequest("x",
            FakeDateTimeProvider.At(2026, 12, 20, 11, 0), FakeDateTimeProvider.At(2026, 12, 20, 10, 0)));

        Assert.True(result.IsFailed);
    }
}
