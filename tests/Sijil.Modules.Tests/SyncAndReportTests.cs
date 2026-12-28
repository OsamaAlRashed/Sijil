using Microsoft.Extensions.DependencyInjection;
using Sijil.Agenda.Abstractions;
using Sijil.Agenda.Reminders;
using Sijil.Commands.Abstractions;
using Sijil.Notes.Abstractions;
using Sijil.Prayer.Abstractions;
using Sijil.Prayer.Enums;
using Sijil.Quran.Abstractions;
using Sijil.Reports.Abstractions;
using Sijil.Sync.Abstractions;
using Sijil.Sync.DependencyInjection;
using Sijil.Sync.Options;
using Sijil.Sync.Services;
using Sijil.Tests.Shared;

namespace Sijil.Modules.Tests;

public sealed class SyncTests : IDisposable
{
    private static readonly DateTimeOffset Now = FakeDateTimeProvider.At(2026, 12, 19, 15, 41);

    private readonly string _driveFolder = Path.Combine(Path.GetTempPath(), $"sijil-drive-{Guid.NewGuid():N}");

    private ServiceProvider Device(string id)
        => ModuleHost.Create(Now, s => s.AddSijilFolderSync(_driveFolder), id).Services;

    [Fact]
    public async Task SyncAsync_ShouldCarryAPrayerMark_FromThePhoneToTheLaptop()
    {
        // Arrange
        var phone = Device("phone");
        var laptop = Device("laptop");
        await phone.GetRequiredService<IPrayerService>().MarkAsPrayedAsync(PrayerName.Asr);

        // Act
        await phone.GetRequiredService<EventLogSync>().SyncAsync();
        var report = await laptop.GetRequiredService<EventLogSync>().SyncAsync();
        var day = await laptop.GetRequiredService<IPrayerService>().GetDayAsync(new DateOnly(2026, 12, 19));

        // Assert
        Assert.Equal(1, report.EventsImported);
        Assert.True(day.Value!.Prayers.Single(p => p.Prayer == PrayerName.Asr).IsPrayed);
    }

    [Fact]
    public async Task SyncAsync_ShouldImportNothing_WhenRunTwice()
    {
        var phone = Device("phone");
        var laptop = Device("laptop");
        await phone.GetRequiredService<INotesService>().CaptureAsync("فكرة", "");
        await phone.GetRequiredService<EventLogSync>().SyncAsync();

        await laptop.GetRequiredService<EventLogSync>().SyncAsync();
        var second = await laptop.GetRequiredService<EventLogSync>().SyncAsync();

        Assert.Equal(0, second.EventsImported);
    }

    [Fact]
    public async Task ClaudeBridge_ShouldWriteTodaysSummary()
    {
        var phone = Device("phone");
        await phone.GetRequiredService<IPrayerService>().MarkAsPrayedAsync(PrayerName.Asr);

        await phone.GetRequiredService<ClaudeBridge>().WriteSummaryAsync();
        var summary = await phone.GetRequiredService<ISyncTarget>().ReadTextAsync(SyncPaths.ClaudeSummary);

        Assert.NotNull(summary);
        Assert.Contains("السبت 19 كانون الأول 2026", summary);
        Assert.Contains("العصر 15:20: تمت 15:41", summary);
    }

    [Fact]
    public async Task ClaudeBridge_ShouldActOnInboxItems_AndTickThem()
    {
        // Arrange
        var phone = Device("phone");
        var target = phone.GetRequiredService<ISyncTarget>();
        await target.WriteTextAsync(SyncPaths.ClaudeInbox, "- [ ] موعد بكرا 5 مع أحمد\n- [ ] كتاب حلو اسمو العادات الذرية\n- [x] قديم\n");

        // Act
        var imported = await phone.GetRequiredService<ClaudeBridge>().ImportInboxAsync();
        var inbox = await target.ReadTextAsync(SyncPaths.ClaudeInbox);
        var appointments = await phone.GetRequiredService<IAgendaService>().GetDayAsync(new DateOnly(2026, 12, 20));
        var notes = await phone.GetRequiredService<INotesService>().GetAsync(ClaudeBridge.InboxTag);

        // Assert
        Assert.Equal(2, imported);
        Assert.Equal("موعد مع أحمد", Assert.Single(appointments).Title);
        Assert.Equal("كتاب حلو اسمو العادات الذرية", Assert.Single(notes).Title);
        Assert.Contains("- [x] موعد بكرا 5 مع أحمد", inbox);
    }

    [Fact]
    public async Task ImportRequestsAsync_Should_ActOnEachFileOnce_When_ClaudeLeavesRequestFiles()
    {
        // Arrange
        var phone = Device("phone");
        var target = phone.GetRequiredService<ISyncTarget>();
        await target.WriteTextAsync($"{SyncPaths.ClaudeRequests}/SijilRequest 1.md", "# طلبات\n- موعد بكرا 5 مع أحمد\n\n2. كتاب حلو اسمو العادات الذرية\n- [x] قديم\n");
        var sut = phone.GetRequiredService<ClaudeBridge>();

        // Act
        var first = await sut.ImportRequestsAsync();
        var second = await sut.ImportRequestsAsync();
        var appointments = await phone.GetRequiredService<IAgendaService>().GetDayAsync(new DateOnly(2026, 12, 20));
        var notes = await phone.GetRequiredService<INotesService>().GetAsync(ClaudeBridge.InboxTag);

        // Assert
        Assert.Equal(2, first);
        Assert.Equal(0, second);
        Assert.Equal("موعد مع أحمد", Assert.Single(appointments).Title);
        Assert.Equal("كتاب حلو اسمو العادات الذرية", Assert.Single(notes).Title);
    }

    [Fact]
    public void ParseRequests_Should_StripBullets_And_SkipHeadingsAndDoneItems()
    {
        var requests = ClaudeBridge.ParseRequests("\uFEFF# عنوان\r\n- [ ] موعد بكرا\r\n* مهمة خبز\r\n1) ملاحظة\r\n- [x] خلص\r\n\r\nسطر عادي").ToList();

        Assert.Equal(["موعد بكرا", "مهمة خبز", "ملاحظة", "سطر عادي"], requests);
    }

    [Fact]
    public async Task ClaudeBridge_ShouldCreateTheInbox_TheFirstTime()
    {
        var phone = Device("phone");

        var imported = await phone.GetRequiredService<ClaudeBridge>().ImportInboxAsync();
        var inbox = await phone.GetRequiredService<ISyncTarget>().ReadTextAsync(SyncPaths.ClaudeInbox);

        Assert.Equal(0, imported);
        Assert.Contains("طلبات لسِجِل", inbox);
        Assert.Equal(0, await phone.GetRequiredService<ClaudeBridge>().ImportInboxAsync());
    }

    [Fact]
    public async Task FolderSyncTarget_ShouldRefusePathsOutsideTheFolder()
    {
        var target = Device("phone").GetRequiredService<ISyncTarget>();

        await Assert.ThrowsAsync<ArgumentException>(() => target.WriteTextAsync("../escape.txt", "x"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_driveFolder))
            Directory.Delete(_driveFolder, recursive: true);
    }
}

public class ReportTests
{
    [Fact]
    public async Task GetDayAsync_ShouldScorePrayersAndWird()
    {
        // Arrange: 4 prayers on time, Asr late (second half of its time), the full wird read.
        var (services, clock) = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 19, 5, 41));
        var prayers = services.GetRequiredService<IPrayerService>();
        var wird = services.GetRequiredService<IWirdService>();

        await prayers.MarkAsPrayedAsync(PrayerName.Fajr);
        await wird.PlanAsync(4, 45);
        await wird.ReadUntilAsync(48);

        clock.Now = FakeDateTimeProvider.At(2026, 12, 19, 12, 31);
        await prayers.MarkAsPrayedAsync(PrayerName.Dhuhr);
        clock.Now = FakeDateTimeProvider.At(2026, 12, 19, 17, 0);
        await prayers.MarkAsPrayedAsync(PrayerName.Asr);
        clock.Now = FakeDateTimeProvider.At(2026, 12, 19, 17, 43);
        await prayers.MarkAsPrayedAsync(PrayerName.Maghrib);
        clock.Now = FakeDateTimeProvider.At(2026, 12, 19, 19, 10);
        await prayers.MarkAsPrayedAsync(PrayerName.Isha);

        // Act
        var report = await services.GetRequiredService<IReportService>().GetDayAsync(new DateOnly(2026, 12, 19));

        // Assert: 4 × 14 + 9 + 30.
        Assert.Equal(4, report.Value!.PrayersOnTime);
        Assert.Equal(95, report.Value.Score);
        Assert.Equal(1, await services.GetRequiredService<IReportService>().GetPrayerStreakAsync(new DateOnly(2026, 12, 19)));
    }
}

public class ClaudeQueueTests
{
    [Fact]
    public async Task ImportRequestsAsync_Should_RunClaudesReading_When_ALineAnswersAQueuedCommand()
    {
        // Arrange
        var folder = Path.Combine(Path.GetTempPath(), "sijil-queue-" + Guid.NewGuid().ToString("N"));
        var (services, _) = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 19, 15, 40), s => s.AddSijilFolderSync(folder));
        var queue = services.GetRequiredService<IClaudeQueue>();
        var queued = (await queue.QueueAsync("ذكرني بالدوا كل تاني يوم الصبح")).Value!;
        var bridge = services.GetRequiredService<ClaudeBridge>();
        await bridge.WriteSummaryAsync();
        var summary = await services.GetRequiredService<ISyncTarget>().ReadTextAsync(SyncPaths.ClaudeSummary);
        await services.GetRequiredService<ISyncTarget>().WriteTextAsync(
            $"{SyncPaths.ClaudeRequests}/SijilRequest a.md", $"# تصحيحات\n- #{queued.Code} ذكرني بالدوا الساعة 9 الصبح\n");

        // Act
        var handled = await bridge.ImportRequestsAsync();

        // Assert
        Assert.Contains($"#{queued.Code}", summary);
        Assert.Equal(1, handled);
        Assert.Empty(await queue.GetPendingAsync());
        Assert.Equal("الدوا", Assert.Single(await services.GetRequiredService<IReminderService>().GetAllAsync()).Title);
    }

    [Fact]
    public async Task QueueVoiceAsync_Should_ListTheTranscriptForClaude_And_RunItsReading()
    {
        // Arrange
        var folder = Path.Combine(Path.GetTempPath(), "sijil-voice-" + Guid.NewGuid().ToString("N"));
        var (services, _) = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 25, 15, 50), s => s.AddSijilFolderSync(folder));
        var sut = services.GetRequiredService<IClaudeQueue>();
        var audio = Convert.ToBase64String("#!AMR\n"u8.ToArray());
        var bridge = services.GetRequiredService<ClaudeBridge>();
        var target = services.GetRequiredService<ISyncTarget>();

        // Act
        var queued = (await sut.QueueVoiceAsync("مو عيد بكرا خمسة مع احمد", "audio/amr", audio)).Value!;
        await bridge.WriteSummaryAsync();
        var summary = await target.ReadTextAsync(SyncPaths.ClaudeSummary);
        var pending = Assert.Single(await sut.GetPendingAsync());
        await target.WriteTextAsync($"{SyncPaths.ClaudeRequests}/SijilRequest v.md", $"#{queued.Code} موعد بكرا 5 مع أحمد\n");
        await bridge.ImportRequestsAsync();

        // Assert
        Assert.Contains($"#{queued.Code}` 🎙", summary);
        Assert.Equal(audio, pending.Voice!.Data);
        Assert.Empty(await sut.GetPendingAsync());
        Assert.Single(await services.GetRequiredService<IAgendaService>().GetDayAsync(new DateOnly(2026, 12, 26)));
    }

    [Theory]
    [InlineData("image/png", "aGVsbG8=")]
    [InlineData("audio/amr", "")]
    public async Task QueueVoiceAsync_Should_Fail_When_ItIsNotARecording(string type, string data)
    {
        var sut = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 25, 15, 50)).Services.GetRequiredService<IClaudeQueue>();

        var result = await sut.QueueVoiceAsync("x", type, data);

        Assert.True(result.IsFailed);
    }

    [Fact]
    public async Task DismissAsync_Should_TakeTheCommandOffTheQueue()
    {
        var (services, _) = ModuleHost.Create(FakeDateTimeProvider.At(2026, 12, 19, 15, 40));
        var queue = services.GetRequiredService<IClaudeQueue>();
        var queued = (await queue.QueueAsync("شي مو مفهوم")).Value!;

        await queue.DismissAsync(queued.Id);

        Assert.Empty(await queue.GetPendingAsync());
    }
}
