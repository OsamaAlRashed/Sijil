using Microsoft.Extensions.DependencyInjection;
using Sijil.Agenda.Reminders;
using Sijil.Commands.Models;
using Sijil.Commands.Parsing;
using Sijil.Commands.Services;
using Sijil.Tests.Shared;

namespace Sijil.Modules.Tests;

public class ReminderTests
{
    private static readonly DateOnly Saturday = new(2026, 12, 19);

    [Fact]
    public async Task GetDayAsync_Should_ListEveryTime_When_TheDayIsInsideTheCourse()
    {
        // Arrange
        var (services, _) = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 19, 7, 0));
        var sut = services.GetRequiredService<IReminderService>();
        await sut.CreateAsync(new ReminderRequest("الدوا", ReminderTimes.Spread(3), Saturday, 10));

        // Act
        var first = await sut.GetDayAsync(Saturday);
        var last = await sut.GetDayAsync(Saturday.AddDays(9));
        var after = await sut.GetDayAsync(Saturday.AddDays(10));

        // Assert
        Assert.Equal([new TimeOnly(8, 0), new TimeOnly(14, 0), new TimeOnly(20, 0)], first.Select(o => o.Time).ToList());
        Assert.Equal(3, last.Count);
        Assert.Empty(after);
        Assert.Equal(FakeDateTimeProvider.At(2026, 12, 19, 14, 0), first[1].At);
    }

    [Fact]
    public async Task MarkDoneAsync_Should_LeaveTheTimeOutOfUpcoming()
    {
        // Arrange
        var (services, clock) = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 19, 7, 0));
        var sut = services.GetRequiredService<IReminderService>();
        var reminder = (await sut.CreateAsync(new ReminderRequest("الدوا", ReminderTimes.Spread(3), Saturday, 2))).Value!;

        // Act
        await sut.MarkDoneAsync(reminder.Id, Saturday, new TimeOnly(8, 0));
        var upcoming = await sut.GetUpcomingAsync(clock.Now, clock.Now.AddDays(7));
        var today = await sut.GetDayAsync(Saturday);

        // Assert
        Assert.Equal(5, upcoming.Count);
        Assert.True(today[0].IsDone);
        Assert.Equal(new TimeOnly(14, 0), upcoming[0].Time);
    }

    [Fact]
    public async Task StopAsync_Should_EndTheReminder_When_ItHadNoEnd()
    {
        var (services, clock) = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 19, 7, 0));
        var sut = services.GetRequiredService<IReminderService>();
        var reminder = (await sut.CreateAsync(new ReminderRequest("فيتامين", [new TimeOnly(9, 0)], Saturday, null))).Value!;

        await sut.StopAsync(reminder.Id);

        Assert.Empty(await sut.GetUpcomingAsync(clock.Now, clock.Now.AddDays(3)));
        Assert.Empty(await sut.GetAllAsync());
        Assert.Single(await sut.GetAllAsync(includeFinished: true));
    }

    [Fact]
    public async Task CreateAsync_Should_Fail_When_ThereAreNoTimes()
    {
        var (services, _) = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 19, 7, 0));

        var result = await services.GetRequiredService<IReminderService>().CreateAsync(new ReminderRequest("x", [], Saturday, 3));

        Assert.True(result.IsFailed);
    }

    [Fact]
    public async Task ExecuteAsync_Should_CreateTheReminder_FromACommand()
    {
        var (services, _) = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 19, 15, 40));

        var outcome = await services.GetRequiredService<ICommandService>().ExecuteAsync("ذكرني بالدوا 3 مرات باليوم لمدة 10 أيام");
        var all = await services.GetRequiredService<IReminderService>().GetAllAsync();

        Assert.True(outcome.IsSucceeded);
        var reminder = Assert.Single(all);
        Assert.Equal("الدوا", reminder.Title);
        Assert.Equal(10, reminder.Days);
        Assert.Equal(3, reminder.Times.Count);
    }
}

public class ReminderParserTests
{
    private static readonly DateTimeOffset Now = FakeDateTimeProvider.At(2026, 12, 19, 15, 40);

    private static ParsedCommand Parse(string input) => CommandParser.Parse(input, Now, FakePrayerTimesProvider.Day);

    [Fact]
    public void TimesPerDay_AndDuration()
    {
        var command = Parse("ذكرني بالدوا 3 مرات باليوم لمدة 10 أيام");

        Assert.Equal(CommandKind.Reminder, command.Kind);
        Assert.Equal("الدوا", command.Title);
        Assert.Equal(10, command.Days);
        Assert.Equal([new TimeOnly(8, 0), new TimeOnly(14, 0), new TimeOnly(20, 0)], command.Times);
        Assert.Equal(new DateOnly(2026, 12, 19), command.Date);
    }

    [Fact]
    public void ExplicitTimes_KeepTheirOrderThroughTheDay()
    {
        var command = Parse("ذكرني بالدوا الساعة 8 و 2 و 8 لمدة اسبوع");

        Assert.Equal([new TimeOnly(8, 0), new TimeOnly(14, 0), new TimeOnly(20, 0)], command.Times);
        Assert.Equal(7, command.Days);
    }

    [Theory]
    [InlineData("تذكير فيتامين الساعة 9 الصبح", "فيتامين", 9)]
    [InlineData("ذكرني اني اشرب مي مرتين باليوم", "اشرب مي", 9)]
    public void Titles_AndFirstTime(string input, string title, int firstHour)
    {
        var command = Parse(input);

        Assert.Equal(title, command.Title);
        Assert.Equal(firstHour, command.Times[0].Hour);
        Assert.Null(command.Days);
    }

    [Fact]
    public void EveryFewHours_FromMorningToNight()
    {
        var command = Parse("ذكرني اشرب مي كل 4 ساعات من بكرا");

        Assert.Equal([new TimeOnly(8, 0), new TimeOnly(12, 0), new TimeOnly(16, 0), new TimeOnly(20, 0)], command.Times);
        Assert.Equal(new DateOnly(2026, 12, 20), command.Date);
        Assert.Equal("اشرب مي", command.Title);
    }

    [Fact]
    public void WithoutATitle_HasAProblem()
        => Assert.False(Parse("ذكرني 3 مرات باليوم").CanExecute);
}
