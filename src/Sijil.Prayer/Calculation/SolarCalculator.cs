using Sijil.Prayer.Models;

namespace Sijil.Prayer.Calculation;

/// <summary>
/// The sun's position for one date and place. All angles are in degrees, all times in hours.
/// </summary>
internal sealed class SolarCalculator
{
    /// <summary>The sun's centre is this far below the horizon at sunrise and sunset (refraction + radius).</summary>
    public const double RiseSetAngle = 0.833;

    private readonly double _julianDate;
    private readonly double _latitude;

    public SolarCalculator(DateOnly date, GeoLocation location)
    {
        _latitude = location.Latitude;
        _julianDate = JulianDate(date) - location.Longitude / (15 * 24.0);
    }

    /// <summary>Solar noon.</summary>
    public double MidDay(double dayPortion)
    {
        var (_, equationOfTime) = SunPosition(_julianDate + dayPortion);
        return FixHour(12 - equationOfTime);
    }

    /// <summary>The time the sun is <paramref name="angle"/> degrees below the horizon. NaN if it never gets there.</summary>
    public double SunAngleTime(double angle, double dayPortion, bool beforeNoon)
    {
        var (declination, _) = SunPosition(_julianDate + dayPortion);
        var noon = MidDay(dayPortion);

        var cosine = (-Sin(angle) - Sin(declination) * Sin(_latitude))
                     / (Cos(declination) * Cos(_latitude));

        if (cosine is < -1 or > 1)
            return double.NaN;

        var t = ArcCos(cosine) / 15;

        return noon + (beforeNoon ? -t : t);
    }

    /// <summary>Asr: when an object's shadow is <paramref name="shadowFactor"/> times its length plus its noon shadow.</summary>
    public double AsrTime(int shadowFactor, double dayPortion)
    {
        var (declination, _) = SunPosition(_julianDate + dayPortion);
        var angle = -ArcCot(shadowFactor + Tan(Math.Abs(_latitude - declination)));

        return SunAngleTime(angle, dayPortion, beforeNoon: false);
    }

    private static (double Declination, double EquationOfTime) SunPosition(double julianDate)
    {
        var d = julianDate - 2451545.0;
        var g = FixAngle(357.529 + 0.98560028 * d);
        var q = FixAngle(280.459 + 0.98564736 * d);
        var l = FixAngle(q + 1.915 * Sin(g) + 0.020 * Sin(2 * g));
        var e = 23.439 - 0.00000036 * d;

        var rightAscension = ArcTan2(Cos(e) * Sin(l), Cos(l)) / 15;
        var equationOfTime = q / 15 - FixHour(rightAscension);
        var declination = ArcSin(Sin(e) * Sin(l));

        return (declination, equationOfTime);
    }

    private static double JulianDate(DateOnly date)
    {
        int year = date.Year, month = date.Month;

        if (month <= 2)
        {
            year -= 1;
            month += 12;
        }

        var a = Math.Floor(year / 100.0);
        var b = 2 - a + Math.Floor(a / 4);

        return Math.Floor(365.25 * (year + 4716)) + Math.Floor(30.6001 * (month + 1)) + date.Day + b - 1524.5;
    }

    #region Degree trigonometry

    private static double Sin(double d) => Math.Sin(d * Math.PI / 180);
    private static double Cos(double d) => Math.Cos(d * Math.PI / 180);
    private static double Tan(double d) => Math.Tan(d * Math.PI / 180);
    private static double ArcSin(double x) => Math.Asin(x) * 180 / Math.PI;
    private static double ArcCos(double x) => Math.Acos(x) * 180 / Math.PI;
    private static double ArcTan2(double y, double x) => Math.Atan2(y, x) * 180 / Math.PI;
    private static double ArcCot(double x) => Math.Atan(1 / x) * 180 / Math.PI;
    private static double FixAngle(double a) => a - 360 * Math.Floor(a / 360);
    private static double FixHour(double h) => h - 24 * Math.Floor(h / 24);

    #endregion
}
