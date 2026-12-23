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

    private static AyahText Ayah(int surah, int ayah, int page) => new(new AyahRef(surah, ayah), "…", null, page, 1);

    [Fact]
    public async Task StopAtAsync_Should_BookmarkTheAyah_And_CountOnlyFinishedPages_When_StoppingMidPage()
    {
        // Arrange
        var sut = ModuleHost.Create(Now).Services.GetRequiredService<IWirdService>();
        await sut.PlanAsync(pagesPerDay: 5, startPage: 47);

        // Act
        var mark = await sut.StopAtAsync(Ayah(2, 260, 49), endsPage: false);

        // Assert
        Assert.Equal(49, mark.Value!.Progress.NextPage);
        Assert.Equal(2, mark.Value.Progress.PagesReadToday);
        Assert.Equal(new AyahRef(2, 260), mark.Value.Progress.Bookmark);
        Assert.Equal(49, mark.Value.Progress.ResumePage);
        Assert.Equal(51, mark.Value.Progress.TodayEndPage);
    }

    [Fact]
    public async Task StopAtAsync_Should_CountThePage_When_TheAyahEndsIt()
    {
        var sut = ModuleHost.Create(Now).Services.GetRequiredService<IWirdService>();
        await sut.PlanAsync(5, 47);

        var mark = await sut.StopAtAsync(Ayah(2, 265, 49), endsPage: true);

        Assert.Equal(50, mark.Value!.Progress.NextPage);
        Assert.Equal(3, mark.Value.Progress.PagesReadToday);
        Assert.Null(mark.Value.Progress.Bookmark);
    }

    [Fact]
    public async Task UndoAsync_Should_PutTheKhatmaBack_When_AMarkWasAMistake()
    {
        // Arrange
        var sut = ModuleHost.Create(Now).Services.GetRequiredService<IWirdService>();
        await sut.PlanAsync(5, 47);
        await sut.StopAtAsync(Ayah(2, 250, 48), endsPage: false);
        var mistake = await sut.StopAtAsync(Ayah(3, 10, 52), endsPage: false);

        // Act
        var progress = await sut.UndoAsync(mistake.Value!.UndoId);

        // Assert
        Assert.Equal(48, progress.Value!.NextPage);
        Assert.Equal(new AyahRef(2, 250), progress.Value.Bookmark);
        Assert.Equal(1, progress.Value.PagesReadToday);
    }

    [Fact]
    public async Task StopAtAsync_Should_MoveTheBookmarkBack_When_AnEarlierMarkWasWrong()
    {
        // Arrange: start at page 1, wrongly marked at page 6, then the real place is on page 3
        var sut = ModuleHost.Create(Now).Services.GetRequiredService<IWirdService>();
        await sut.PlanAsync(5, 1);
        await sut.StopAtAsync(Ayah(2, 40, 6), endsPage: false);

        // Act
        var mark = await sut.StopAtAsync(Ayah(2, 16, 3), endsPage: false);

        // Assert
        Assert.True(mark.IsSucceeded);
        Assert.Equal(3, mark.Value!.Progress.NextPage);
        Assert.Equal(new AyahRef(2, 16), mark.Value.Progress.Bookmark);
        Assert.Equal(2, mark.Value.Progress.PagesReadToday);
    }

    [Fact]
    public async Task UndoAsync_Should_RestoreTheWrongMark_When_TheCorrectionIsTakenBack()
    {
        var sut = ModuleHost.Create(Now).Services.GetRequiredService<IWirdService>();
        await sut.PlanAsync(5, 1);
        await sut.StopAtAsync(Ayah(2, 40, 6), endsPage: false);
        var correction = await sut.StopAtAsync(Ayah(2, 16, 3), endsPage: false);

        var progress = await sut.UndoAsync(correction.Value!.UndoId);

        Assert.Equal(6, progress.Value!.NextPage);
        Assert.Equal(new AyahRef(2, 40), progress.Value.Bookmark);
    }

    [Fact]
    public void KhatmaPlan_ShouldComputeDaysToFinish()
        => Assert.Equal(151, new KhatmaPlan(4, 1, new DateOnly(2026, 12, 1)).DaysToFinish(1));
}

public class KhatmaHistoryTests
{
    private static readonly DateTimeOffset Now = FakeDateTimeProvider.At(2026, 12, 19, 15, 40);

    private static AyahText Ayah(int surah, int ayah, int page) => new(new AyahRef(surah, ayah), "…", null, page, 1);

    [Fact]
    public async Task GetKhatmasAsync_Should_RecordWhenEachKhatmaStartedAndFinished()
    {
        // Arrange
        var (services, clock) = ModuleHost.Create(Now);
        var sut = services.GetRequiredService<IWirdService>();
        await sut.PlanAsync(20, 1);
        await sut.StopAtAsync(Ayah(2, 100, 15), endsPage: false);
        clock.Advance(TimeSpan.FromDays(3));
        await sut.PlanAsync(30, 14);
        clock.Advance(TimeSpan.FromDays(10));
        await sut.StopAtAsync(Ayah(114, 6, 604), endsPage: true);
        clock.Advance(TimeSpan.FromDays(1));
        await sut.PlanAsync(10, 1);
        await sut.StopAtAsync(Ayah(2, 20, 4), endsPage: false);

        // Act
        var khatmas = await sut.GetKhatmasAsync();

        // Assert
        Assert.Equal(2, khatmas.Count);
        var first = khatmas[1];
        Assert.Equal(new DateOnly(2026, 12, 19), first.StartedOn);
        Assert.Equal(new DateOnly(2027, 1, 1), first.FinishedOn);
        Assert.Equal(14, first.Days);
        Assert.False(khatmas[0].IsFinished);
        Assert.Equal(new DateOnly(2027, 1, 2), khatmas[0].StartedOn);
    }
}

public class NoteArchiveTests
{
    [Fact]
    public async Task RestoreAsync_Should_BringAnArchivedNoteBack()
    {
        var sut = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 19, 15, 40)).Services.GetRequiredService<INotesService>();
        var note = (await sut.CaptureAsync("فكرة", "")).Value!;
        await sut.ArchiveAsync(note.Id);

        Assert.Single(await sut.GetArchivedAsync());
        await sut.RestoreAsync(note.Id);

        Assert.Empty(await sut.GetArchivedAsync());
        Assert.Single(await sut.GetAsync());
    }
}

public class NoteImageTests
{
    private static readonly string Png = Convert.ToBase64String([0x89, 0x50, 0x4E, 0x47, 1, 2, 3]);

    [Fact]
    public async Task AddImageAsync_Should_KeepThePictureWithTheNote()
    {
        // Arrange
        var sut = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 23, 22, 0)).Services.GetRequiredService<INotesService>();
        var note = (await sut.CaptureAsync("إيصال", "")).Value!;

        // Act
        var image = await sut.AddImageAsync(note.Id, "image/png", Png);
        var saved = (await sut.GetAsync()).Single();

        // Assert
        Assert.True(image.IsSucceeded);
        Assert.Equal(Png, Assert.Single(saved.Images).Data);
        Assert.StartsWith("data:image/png;base64,", saved.Images[0].DataUrl);
    }

    [Fact]
    public async Task RemoveImageAsync_Should_TakeThePictureOut()
    {
        var sut = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 23, 22, 0)).Services.GetRequiredService<INotesService>();
        var note = (await sut.CaptureAsync("إيصال", "")).Value!;
        var image = (await sut.AddImageAsync(note.Id, "image/png", Png)).Value!;

        await sut.RemoveImageAsync(note.Id, image.Id);

        Assert.Empty((await sut.GetAsync()).Single().Images);
    }

    [Theory]
    [InlineData("text/plain", "aGVsbG8=")]
    [InlineData("image/png", "not base64!")]
    public async Task AddImageAsync_Should_Fail_When_ItIsNotAPicture(string type, string data)
    {
        var sut = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 23, 22, 0)).Services.GetRequiredService<INotesService>();
        var note = (await sut.CaptureAsync("x", "")).Value!;

        var result = await sut.AddImageAsync(note.Id, type, data);

        Assert.True(result.IsFailed);
    }
}
