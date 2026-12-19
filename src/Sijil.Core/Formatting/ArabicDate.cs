using System.Globalization;

namespace Sijil.Core.Formatting;

/// <summary>
/// Dates the way the app shows them: Levantine month names (كانون الأول، شباط…) and the Hijri date.
/// </summary>
public static class ArabicDate
{
    private static readonly string[] Months =
        ["كانون الثاني", "شباط", "آذار", "نيسان", "أيار", "حزيران", "تموز", "آب", "أيلول", "تشرين الأول", "تشرين الثاني", "كانون الأول"];

    private static readonly string[] Days =
        ["الأحد", "الاثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت"];

    private static readonly string[] HijriMonths =
        ["محرم", "صفر", "ربيع الأول", "ربيع الآخر", "جمادى الأولى", "جمادى الآخرة", "رجب", "شعبان", "رمضان", "شوال", "ذو القعدة", "ذو الحجة"];

    private static readonly UmAlQuraCalendar UmmAlQura = new();

    public static string DayName(DayOfWeek day) => Days[(int)day];

    public static string MonthName(int month) => Months[month - 1];

    /// <summary>السبت 19 كانون الأول</summary>
    public static string Format(DateOnly date, bool withYear = false)
        => $"{DayName(date.DayOfWeek)} {date.Day} {MonthName(date.Month)}{(withYear ? $" {date.Year}" : "")}";

    /// <summary>9 رجب 1448 (Umm al-Qura; may differ by a day from local moon sighting).</summary>
    public static string Hijri(DateOnly date)
    {
        var dateTime = date.ToDateTime(TimeOnly.MinValue);

        if (dateTime < UmmAlQura.MinSupportedDateTime || dateTime > UmmAlQura.MaxSupportedDateTime)
            return string.Empty;

        return $"{UmmAlQura.GetDayOfMonth(dateTime)} {HijriMonths[UmmAlQura.GetMonth(dateTime) - 1]} {UmmAlQura.GetYear(dateTime)}";
    }
}
