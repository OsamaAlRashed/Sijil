namespace Sijil.App.Services;

/// <summary>A reciter whose ayah-by-ayah recordings are on everyayah.com.</summary>
public sealed record QuranReciter(string Id, string Name);

/// <summary>
/// Recitation for checking pronunciation. Audio streams from everyayah.com (one mp3 per ayah, named SSSAAA.mp3),
/// so it needs the internet; the text and tafsir stay offline.
/// </summary>
public static class QuranReciters
{
    public static IReadOnlyList<QuranReciter> All { get; } =
    [
        new("Husary_128kbps", "محمود خليل الحصري"),
        new("Alafasy_128kbps", "مشاري العفاسي"),
        new("Minshawy_Murattal_128kbps", "محمد صديق المنشاوي"),
        new("Abdul_Basit_Murattal_192kbps", "عبد الباسط عبد الصمد"),
        new("MaherAlMuaiqly128kbps", "ماهر المعيقلي"),
    ];

    public static QuranReciter Default => All[0];

    public static QuranReciter Find(string? id) => All.FirstOrDefault(r => r.Id == id) ?? Default;

    public static string AyahUrl(string reciterId, int surah, int ayah)
        => $"https://everyayah.com/data/{reciterId}/{surah:000}{ayah:000}.mp3";
}
