using Microsoft.Extensions.DependencyInjection;
using Sijil.Notes.Abstractions;
using Sijil.Notes.Services;
using Sijil.Quran.Abstractions;
using Sijil.Quran.Models;
using Sijil.Tests.Shared;

namespace Sijil.Modules.Tests;

public class NotesTests
{
    private static readonly DateTimeOffset Now = FakeDateTimeProvider.At(2026, 12, 19, 22, 12);

    [Fact]
    public async Task CaptureAsync_ShouldNormalizeTags()
    {
        var sut = ModuleHost.Create(Now).Services.GetRequiredService<INotesService>();

        var note = await sut.CaptureAsync("تأمّل", "على قدّ الوسع", ["#تأملات", " تأملات ", "Ideas"]);

        Assert.Equal(new[] { "تأملات", "ideas" }, note.Value!.Tags);
    }

    [Fact]
    public async Task UntaggedNotes_ShouldWaitInTheInbox()
    {
        var sut = ModuleHost.Create(Now).Services.GetRequiredService<INotesService>();

        var note = await sut.CaptureAsync("فكرة سريعة", "");

        Assert.True(note.Value!.IsInInbox);
    }

    [Fact]
    public async Task GetAsync_ShouldPutPinnedNotesFirst_AndHideArchived()
    {
        // Arrange
        var (services, clock) = ModuleHost.Create(Now);
        var sut = services.GetRequiredService<INotesService>();
        var pinned = await sut.CaptureAsync("مثبّتة", "");
        clock.Advance(TimeSpan.FromMinutes(1));
        var archived = await sut.CaptureAsync("مؤرشفة", "");
        clock.Advance(TimeSpan.FromMinutes(1));
        await sut.CaptureAsync("جديدة", "");

        // Act
        await sut.PinAsync(pinned.Value!.Id, true);
        await sut.ArchiveAsync(archived.Value!.Id);
        var notes = await sut.GetAsync();

        // Assert
        Assert.Equal(["مثبّتة", "جديدة"], notes.Select(n => n.Title));
    }

    [Fact]
    public async Task CaptureAsync_ShouldKeepTheLinkedAyah()
    {
        var sut = ModuleHost.Create(Now).Services.GetRequiredService<INotesService>();

        var note = await sut.CaptureAsync("تأمّل", "...", ["تأملات"], new AyahRef(2, 286));
        var read = Assert.Single(await sut.GetAsync("تأملات"));

        Assert.Equal(new AyahRef(2, 286), read.Ayah);
        Assert.Equal(note.Value!.Id, read.Id);
    }

    [Fact]
    public void NormalizeTag_ShouldIgnoreHashAndCase()
        => Assert.Equal("لعبة_لاب", NotesService.NormalizeTag("  #لعبة لاب "));
}

public class WirdTests
{
    private static readonly DateTimeOffset Now = FakeDateTimeProvider.At(2026, 12, 19, 6, 10);

    [Fact]
    public async Task ReadUntilAsync_ShouldAdvanceTheKhatma_AndCountToday()
    {
        // Arrange
        var sut = ModuleHost.Create(Now).Services.GetRequiredService<IWirdService>();
        await sut.PlanAsync(pagesPerDay: 4, startPage: 47);

        // Act
        var progress = await sut.ReadUntilAsync(48);

        // Assert
        Assert.Equal(49, progress.Value!.NextPage);
        Assert.Equal(2, progress.Value.PagesReadToday);
        Assert.False(progress.Value.IsTodayDone);
        Assert.Equal(139, progress.Value.DaysRemaining);
    }

    [Fact]
    public async Task ReadUntilAsync_ShouldRefuse_GoingBackwards()
    {
        var sut = ModuleHost.Create(Now).Services.GetRequiredService<IWirdService>();
        await sut.PlanAsync(4, 100);

        var result = await sut.ReadUntilAsync(50);

        Assert.True(result.IsFailed);
    }

    [Fact]
    public void KhatmaPlan_ShouldComputeDaysToFinish()
        => Assert.Equal(151, new KhatmaPlan(4, 1, new DateOnly(2026, 12, 1)).DaysToFinish(1));
}
