using Microsoft.Extensions.DependencyInjection;
using Sijil.Agenda.Tasks;
using Sijil.Commands.Models;
using Sijil.Commands.Services;
using Sijil.Quran.Data;
using Sijil.Quran.Models;
using Sijil.Tests.Shared;

namespace Sijil.Modules.Tests;

public class TaskTests
{
    [Fact]
    public async Task UnfinishedTasks_CarryOverToToday()
    {
        // Arrange
        var (services, clock) = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 18, 9, 0));
        var sut = services.GetRequiredService<ITaskService>();
        var done = await sut.AddAsync("خلصت");
        await sut.AddAsync("لسا");
        await sut.CompleteAsync(done.Value!.Id);

        // Act
        clock.Now = FakeDateTimeProvider.At(2026, 12, 19, 9, 0);
        var today = await sut.GetDayAsync(new DateOnly(2026, 12, 19));

        // Assert
        var carried = Assert.Single(today);
        Assert.Equal("لسا", carried.Title);
        Assert.True(carried.IsOverdue(clock.Now, new DateOnly(2026, 12, 19)));
    }

    [Fact]
    public async Task GetDayAsync_Should_KeepAnOverdueTask_When_ItIsTickedToday()
    {
        // Arrange
        var (services, clock) = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 18, 9, 0));
        var sut = services.GetRequiredService<ITaskService>();
        var task = await sut.AddAsync("من مبارح");
        clock.Now = FakeDateTimeProvider.At(2026, 12, 19, 9, 0);

        // Act
        await sut.CompleteAsync(task.Value!.Id);
        var today = await sut.GetDayAsync(new DateOnly(2026, 12, 19));

        // Assert
        Assert.True(Assert.Single(today).IsDone);
    }

    [Fact]
    public async Task GetCompletedAsync_Should_ListRecentlyFinishedTasks_NewestFirst()
    {
        // Arrange
        var (services, clock) = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 10, 9, 0));
        var sut = services.GetRequiredService<ITaskService>();
        var old = await sut.AddAsync("قديمة");
        await sut.CompleteAsync(old.Value!.Id);
        clock.Now = FakeDateTimeProvider.At(2026, 12, 18, 9, 0);
        var first = await sut.AddAsync("أولى");
        await sut.CompleteAsync(first.Value!.Id);
        clock.Now = FakeDateTimeProvider.At(2026, 12, 19, 9, 0);
        var second = await sut.AddAsync("تانية");
        await sut.CompleteAsync(second.Value!.Id);
        await sut.AddAsync("لسا");

        // Act
        var done = await sut.GetCompletedAsync(7);

        // Assert
        Assert.Equal(["تانية", "أولى"], done.Select(t => t.Title));
    }

    [Fact]
    public async Task RemoveAsync_HidesTheTask()
    {
        var (services, _) = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 19, 9, 0));
        var sut = services.GetRequiredService<ITaskService>();
        var task = await sut.AddAsync("x");

        await sut.RemoveAsync(task.Value!.Id);

        Assert.Empty(await sut.GetDayAsync(new DateOnly(2026, 12, 19)));
    }
}

public class CommandServiceTests
{
    [Fact]
    public async Task ExecuteAsync_ShouldScheduleTheAppointment_AndReportThePrayerInside()
    {
        var (services, _) = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 19, 15, 40));
        var sut = services.GetRequiredService<ICommandService>();

        var outcome = await sut.ExecuteAsync("موعد بكرا 5 مع أحمد بالمول");

        Assert.True(outcome.IsSucceeded);
        Assert.NotNull(outcome.Value.CreatedId);
        Assert.Equal(Prayer.Enums.PrayerName.Maghrib, Assert.Single(outcome.Value.Command.Conflicts).Prayer);
    }

    [Fact]
    public async Task ExecuteAsync_Wird_WithoutPage_FinishesTodaysPortion()
    {
        var (services, _) = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 19, 6, 0));
        var wird = services.GetRequiredService<Quran.Abstractions.IWirdService>();
        await wird.PlanAsync(4, 45);

        var outcome = await services.GetRequiredService<ICommandService>().ExecuteAsync("ورد");
        var progress = await wird.GetProgressAsync(new DateOnly(2026, 12, 19));

        Assert.Equal(CommandKind.Wird, outcome.Value!.Command.Kind);
        Assert.Equal(49, progress.Value!.NextPage);
        Assert.True(progress.Value.IsTodayDone);
    }
}

public class QuranTextTests
{
    private static BundledQuranTextSource CreateSut()
        => new(() => Task.FromResult<Stream>(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Data", "quran-sample.json"))));

    [Fact]
    public async Task GetAyahAsync_ShouldReturnTextTafsirAndPage()
    {
        var ayah = await CreateSut().GetAyahAsync(new AyahRef(2, 286));

        Assert.True(ayah.IsSucceeded);
        Assert.StartsWith("لا يكلف", WithoutDiacritics(ayah.Value.Text));
        Assert.Equal(49, ayah.Value.Page);
        Assert.False(string.IsNullOrWhiteSpace(ayah.Value.Tafsir));
    }

    /// <summary>Diacritics come in different orders across sources; compare letters only.</summary>
    private static string WithoutDiacritics(string text)
        => new(text.Where(c => c is not ((>= '\u064B' and <= '\u065F') or '\u0670' or (>= '\u06D6' and <= '\u06ED'))).ToArray());

    [Fact]
    public async Task GetPageAsync_ShouldReturnAlFatihaOnPageOne()
        => Assert.Equal(7, (await CreateSut().GetPageAsync(1)).Count);

    [Fact]
    public async Task GetAyahAsync_ShouldFail_ForAnAyahThatDoesNotExist()
        => Assert.True((await CreateSut().GetAyahAsync(new AyahRef(1, 99))).IsFailed);
}
