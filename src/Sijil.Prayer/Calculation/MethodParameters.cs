using Sijil.Prayer.Enums;

namespace Sijil.Prayer.Calculation;

/// <summary>
/// The angles and official minute adjustments of each calculation method.
/// </summary>
internal sealed record MethodParameters(
    double FajrAngle,
    double IshaAngle,
    int? IshaMinutesAfterMaghrib,
    MinuteAdjustments Adjust)
{
    public static MethodParameters For(CalculationMethod method) => method switch
    {
        // Adjustments checked against the published IACAD (Dubai) timetable.
        CalculationMethod.Dubai => new(18.2, 18.2, null, new(Sunrise: -4, Dhuhr: 3, Asr: 1, Maghrib: 3)),
        CalculationMethod.UmmAlQura => new(18.5, 0, 90, MinuteAdjustments.None),
        CalculationMethod.MuslimWorldLeague => new(18, 17, null, MinuteAdjustments.None),
        CalculationMethod.Egyptian => new(19.5, 17.5, null, MinuteAdjustments.None),
        _ => throw new ArgumentOutOfRangeException(nameof(method), method, null),
    };
}

internal sealed record MinuteAdjustments(
    int Fajr = 0,
    int Sunrise = 0,
    int Dhuhr = 0,
    int Asr = 0,
    int Maghrib = 0,
    int Isha = 0)
{
    public static MinuteAdjustments None { get; } = new();
}
