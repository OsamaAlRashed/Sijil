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

public class ReminderPhrasingTests
{
    private static readonly DateTimeOffset Now = FakeDateTimeProvider.At(2026, 12, 19, 15, 40);

    [Theory]
    [InlineData("ذكرني اشرب الدوا كل يوم ٣ مرات", "اشرب الدوا", 3, null)]
    [InlineData("ذكرني بالدوا تلات مرات باليوم لمدة عشر ايام", "الدوا", 3, 10)]
    [InlineData("ذكرني آخد الفيتامين كل يوم الصبح", "آخد الفيتامين", 1, null)]
    [InlineData("ذكرني بالدوا الصبح والمسا لمدة أسبوع", "الدوا", 2, 7)]
    [InlineData("ذكرني بالدوا مرتين يوميا لمدة 5 ايام", "الدوا", 2, 5)]
    [InlineData("ذكرني بالقطرة ٤ مرات في اليوم لمدة اسبوعين", "القطرة", 4, 14)]
    [InlineData("ذكرني بالدوا ٣ مرات كل يوم لعشر ايام", "الدوا", 3, 10)]
    [InlineData("ذكرني آخد حبة الضغط قبل النوم", "آخد حبة الضغط", 1, null)]
    [InlineData("ذكرني اشرب دوا الأجرين كل يوم تلت مرات لمدة أسبوع", "اشرب دوا الأجرين", 3, 7)]
    [InlineData("ذكرني بالدوا عالفطور والغدا والعشا لأسبوع", "الدوا", 3, 7)]
    public void Phrasings(string input, string title, int timesPerDay, int? days)
    {
        var command = CommandParser.Parse(input, Now, FakePrayerTimesProvider.Day);

        Assert.Equal(CommandKind.Reminder, command.Kind);
        Assert.Equal(title, command.Title);
        Assert.Equal(timesPerDay, command.Times.Count);
        Assert.Equal(days, command.Days);
    }
}

public class UnclearCommandTests
{
    [Fact]
    public void IsUnclear_Should_BeTrue_When_ScheduleWordsAreLeftInTheTitle()
    {
        var command = CommandParser.Parse("ذكرني بالدوا كل تاني يوم", FakeDateTimeProvider.At(2026, 12, 19, 15, 40), FakePrayerTimesProvider.Day);

        Assert.True(command.IsUnclear);
    }

    [Fact]
    public void IsUnclear_Should_BeFalse_When_EverythingWasUnderstood()
        => Assert.False(CommandParser.Parse("ذكرني بالدوا 3 مرات باليوم لمدة 10 أيام", FakeDateTimeProvider.At(2026, 12, 19, 15, 40), FakePrayerTimesProvider.Day).IsUnclear);
}

public class EditingTests
{
    private static readonly DateOnly Saturday = new(2026, 12, 19);

    [Fact]
    public async Task UnmarkDoneAsync_Should_BringTheTimeBack_When_ItWasTickedByMistake()
    {
        // Arrange
        var (services, clock) = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 19, 7, 0));
        var sut = services.GetRequiredService<IReminderService>();
        var reminder = (await sut.CreateAsync(new ReminderRequest("الدوا", ReminderTimes.Spread(3), Saturday, 3))).Value!;
        await sut.MarkDoneAsync(reminder.Id, Saturday, new TimeOnly(14, 0));

        // Act
        await sut.UnmarkDoneAsync(reminder.Id, Saturday, new TimeOnly(14, 0));

        // Assert
        Assert.All(await sut.GetDayAsync(Saturday), o => Assert.False(o.IsDone));
        Assert.Equal(9, (await sut.GetUpcomingAsync(clock.Now, clock.Now.AddDays(7))).Count);
    }

    [Fact]
    public async Task EditAsync_Should_ChangeTheTimesAndLength()
    {
        var (services, _) = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 19, 7, 0));
        var sut = services.GetRequiredService<IReminderService>();
        var reminder = (await sut.CreateAsync(new ReminderRequest("الدوا", ReminderTimes.Spread(3), Saturday, 10))).Value!;

        await sut.EditAsync(reminder.Id, new ReminderRequest("دوا الضغط", [new TimeOnly(9, 0), new TimeOnly(21, 0)], Saturday, 5));
        var edited = await sut.GetAsync(reminder.Id);

        Assert.Equal("دوا الضغط", edited!.Title);
        Assert.Equal(2, edited.Times.Count);
        Assert.Empty(await sut.GetDayAsync(Saturday.AddDays(5)));
    }

    [Fact]
    public async Task AgendaEditAsync_Should_ChangeTheAppointment()
    {
        var (services, _) = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 19, 7, 0));
        var sut = services.GetRequiredService<Sijil.Agenda.Abstractions.IAgendaService>();
        var start = FakeDateTimeProvider.At(2026, 12, 20, 10, 0);
        var created = await sut.ScheduleAsync(new Sijil.Agenda.Models.AppointmentRequest("دكتور", start, start.AddHours(1)));

        var edited = await sut.EditAsync(created.Value!.Appointment.Id,
            new Sijil.Agenda.Models.AppointmentRequest("دكتور الأسنان", start.AddHours(2), start.AddHours(3), "العيادة"));
        var loaded = await sut.GetAsync(created.Value.Appointment.Id);

        Assert.True(edited.IsSucceeded);
        Assert.Equal("دكتور الأسنان", loaded!.Title);
        Assert.Equal("العيادة", loaded.Place);
        Assert.Equal(start.AddHours(2), loaded.Start);
    }

    [Fact]
    public async Task TaskEditAsync_Should_RenameAndMove()
    {
        var (services, _) = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 19, 7, 0));
        var sut = services.GetRequiredService<Sijil.Agenda.Tasks.ITaskService>();
        var task = (await sut.AddAsync("خبز")).Value!;

        await sut.EditAsync(task.Id, "خبز وحليب", Saturday.AddDays(1), null);

        Assert.Empty(await sut.GetDayAsync(Saturday));
        Assert.Equal("خبز وحليب", Assert.Single(await sut.GetDayAsync(Saturday.AddDays(1))).Title);
    }
}
