namespace Sijil.Prayer.Enums;

/// <summary>
/// The authority whose angles are used to compute Fajr and Isha.
/// </summary>
public enum CalculationMethod
{
    /// <summary>Dubai (IACAD): 18.2° / 18.2°, with its official minute adjustments.</summary>
    Dubai = 1,

    /// <summary>Umm al-Qura, Makkah: 18.5°, Isha 90 minutes after Maghrib.</summary>
    UmmAlQura = 2,

    /// <summary>Muslim World League: 18° / 17°.</summary>
    MuslimWorldLeague = 3,

    /// <summary>Egyptian General Authority of Survey: 19.5° / 17.5°.</summary>
    Egyptian = 4,
}
