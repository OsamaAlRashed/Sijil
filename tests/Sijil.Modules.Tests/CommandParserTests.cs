using Sijil.Commands.Models;
using Sijil.Commands.Parsing;
using Sijil.Prayer.Models;
using Sijil.Tests.Shared;

namespace Sijil.Modules.Tests;

public class CommandParserTests
{
    // Saturday 19 December 2026, 15:40 in Dubai.
    private static readonly DateTimeOffset Now = FakeDateTimeProvider.At(2026, 12, 19, 15, 40);

    private static ParsedCommand Parse(string input)
        => CommandParser.Parse(input, Now, FakePrayerTimesProvider.Day);

    [Fact]
    public void Appointment_WithDayTimePersonAndPlace()
    {
        var command = Parse("موعد بكرا 5 مع أحمد بالمول");

        Assert.Equal(CommandKind.Appointment, command.Kind);
        Assert.Equal("موعد مع أحمد", command.Title);
        Assert.Equal(FakeDateTimeProvider.At(2026, 12, 20, 17, 0), command.Start);
        Assert.Equal(FakeDateTimeProvider.At(2026, 12, 20, 18, 0), command.End);
        Assert.Equal("المول", command.Place);
        Assert.True(command.CanExecute);
    }

    [Theory]
    [InlineData("موعد بكرا 10 الصبح", 20, 10, 0)]
    [InlineData("موعد بكرا 8 المسا", 20, 20, 0)]
    [InlineData("موعد بكرا الساعة 5 ونص", 20, 17, 30)]
    [InlineData("موعد بكرا 6 الا ربع", 20, 17, 45)]
    [InlineData("موعد بكرا 14:15", 20, 14, 15)]
    [InlineData("موعد بعد بكرا 9", 21, 9, 0)]
    [InlineData("موعد ٧:٣٠ المسا", 19, 19, 30)]
    public void Appointment_Times(string input, int day, int hour, int minute)
        => Assert.Equal(FakeDateTimeProvider.At(2026, 12, day, hour, minute), Parse(input).Start);

    [Fact]
    public void Time_WithoutDay_MeansTheNextOccurrence()
    {
        // It's 15:40, so "3" (15:00) has passed today: it means tomorrow.
        Assert.Equal(FakeDateTimeProvider.At(2026, 12, 20, 15, 0), Parse("موعد 3").Start);
        Assert.Equal(FakeDateTimeProvider.At(2026, 12, 19, 17, 0), Parse("موعد 5").Start);
    }

    [Theory]
    [InlineData("اجتماع الخميس 10", 24)]
    [InlineData("اجتماع يوم الاثنين 10", 21)]
    [InlineData("اجتماع السبت الجاي 10", 26)]
    public void Weekdays(string input, int expectedDay)
        => Assert.Equal(new DateOnly(2026, 12, expectedDay), Parse(input).Date);

    [Fact]
    public void Meeting_KeepsItsWordInTheTitle()
        => Assert.Equal("اجتماع فريق المشروع", Parse("اجتماع فريق المشروع الخميس 10").Title);

    [Fact]
    public void AfterAPrayer_StartsWhenThereIsTimeToPray()
    {
        // Maghrib 17:39 + 20 min, rounded up to 18:00.
        var command = Parse("موعد بكرا بعد المغرب مع خالد");

        Assert.Equal(FakeDateTimeProvider.At(2026, 12, 20, 18, 0), command.Start);
        Assert.Equal("موعد مع خالد", command.Title);
    }

    [Fact]
    public void Duration_IsUnderstood()
        => Assert.Equal(TimeSpan.FromHours(2), Parse("موعد بكرا 5 لمدة ساعتين").End - Parse("موعد بكرا 5 لمدة ساعتين").Start);

    [Fact]
    public void Appointment_WithoutTime_AsksForIt()
    {
        var command = Parse("موعد مع أحمد");

        Assert.False(command.CanExecute);
        Assert.NotNull(command.Problem);
    }

    [Fact]
    public void Task_BeforeAPrayer_IsDueAtTheAdhan()
    {
        var command = Parse("مهمة اشتري خبز قبل المغرب");

        Assert.Equal(CommandKind.Task, command.Kind);
        Assert.Equal("اشتري خبز", command.Title);
        Assert.Equal(FakeDateTimeProvider.At(2026, 12, 19, 17, 39), command.Due);
    }

    [Fact]
    public void Note_WithColonAndTags()
    {
        var command = Parse("ملاحظة: فكرة فيديو ألعاب المغناطيس #لعبة_لاب");

        Assert.Equal(CommandKind.Note, command.Kind);
        Assert.Equal("فكرة فيديو ألعاب المغناطيس", command.Title);
        Assert.Equal(new[] { "لعبة_لاب" }, command.Tags);
    }

    [Fact]
    public void AnythingElse_IsANoteForTheInbox()
    {
        var command = Parse("لازم أتصل بالبنك");

        Assert.Equal(CommandKind.Task, command.Kind);
        Assert.Equal(CommandKind.Note, Parse("كتاب حلو اسمو العادات الذرية").Kind);
    }

    [Theory]
    [InlineData("ورد لصفحة 52", 52)]
    [InlineData("قرأت لحد صفحة ٥٢", 52)]
    [InlineData("ورد", null)]
    public void Wird(string input, int? page)
    {
        var command = Parse(input);

        Assert.Equal(CommandKind.Wird, command.Kind);
        Assert.Equal(page, command.ToPage);
    }

    [Fact]
    public void LeadingSlash_IsIgnored()
        => Assert.Equal(CommandKind.Appointment, Parse("/موعد بكرا 5").Kind);

    [Theory]
    [InlineData(5, null, 17)]
    [InlineData(9, null, 9)]
    [InlineData(12, null, 12)]
    [InlineData(1, "الظهر", 13)]
    [InlineData(12, "بالليل", 0)]
    [InlineData(6, "الصبح", 6)]
    public void ResolveHour_Heuristics(int hour, string? period, int expected)
        => Assert.Equal(expected, CommandParser.ResolveHour(hour, 0, period).Hour);
}
