using System.IO.Compression;
using System.Text.Json;
using Sijil.Core.Results;
using Sijil.Quran.Abstractions;
using Sijil.Quran.Models;

namespace Sijil.Quran.Data;

/// <summary>
/// Reads the Quran text and tafsir shipped with the app (<c>quran.json.gz</c>), so the wird works offline.
/// The file is read once, on first use, and kept in memory (about 4 MB).
/// </summary>
/// <remarks>
/// Format: <c>{ surahs: [{ n, name, count }], ayat: [[surah, ayah, page, juz, text, tafsir], …] }</c>.
/// </remarks>
public sealed class BundledQuranTextSource(Func<Task<Stream>> openData) : IQuranTextSource
{
    private readonly SemaphoreSlim _loading = new(1, 1);
    private QuranData? _data;

    /// <inheritdoc/>
    public async Task<SijilResult<AyahText>> GetAyahAsync(AyahRef ayah, CancellationToken cancellationToken = default)
    {
        var data = await LoadAsync(cancellationToken);

        return data.ByRef.TryGetValue(ayah, out var text)
            ? text
            : SijilResult.Failed<AyahText>($"Ayah {ayah} doesn't exist.");
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AyahText>> GetPageAsync(int page, CancellationToken cancellationToken = default)
    {
        var data = await LoadAsync(cancellationToken);
        return data.ByPage.TryGetValue(page, out var ayat) ? ayat : [];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<SurahInfo>> GetSurahsAsync(CancellationToken cancellationToken = default)
        => (await LoadAsync(cancellationToken)).Surahs;

    private async Task<QuranData> LoadAsync(CancellationToken cancellationToken)
    {
        if (_data is not null)
            return _data;

        await _loading.WaitAsync(cancellationToken);

        try
        {
            return _data ??= await ReadAsync(cancellationToken);
        }
        finally
        {
            _loading.Release();
        }
    }

    private async Task<QuranData> ReadAsync(CancellationToken cancellationToken)
    {
        // App-package streams aren't always seekable, so copy first (the file is under 1 MB gzipped).
        var buffer = new MemoryStream();
        await using (var raw = await openData())
            await raw.CopyToAsync(buffer, cancellationToken);

        buffer.Position = 0;
        var bytes = buffer.GetBuffer();
        var isGzip = buffer.Length > 2 && bytes[0] == 0x1f && bytes[1] == 0x8b;

        // Accept the file gzipped (as shipped) or plain (as in tests).
        await using Stream json = isGzip ? new GZipStream(buffer, CompressionMode.Decompress) : buffer;

        using var document = await JsonDocument.ParseAsync(json, cancellationToken: cancellationToken);
        var root = document.RootElement;

        var surahs = root.GetProperty("surahs").EnumerateArray()
            .Select(s => new SurahInfo(s.GetProperty("n").GetInt32(), s.GetProperty("name").GetString()!, s.GetProperty("count").GetInt32()))
            .ToList();

        var ayat = root.GetProperty("ayat").EnumerateArray()
            .Select(a => new AyahText(
                new AyahRef(a[0].GetInt32(), a[1].GetInt32()),
                Text: a[4].GetString()!,
                Tafsir: a[5].GetString(),
                Page: a[2].GetInt32(),
                Juz: a[3].GetInt32()))
            .ToList();

        return new QuranData(
            surahs,
            ayat.ToDictionary(a => a.Ref),
            ayat.GroupBy(a => a.Page).ToDictionary(g => g.Key, g => (IReadOnlyList<AyahText>)g.ToList()));
    }

    private sealed record QuranData(
        IReadOnlyList<SurahInfo> Surahs,
        Dictionary<AyahRef, AyahText> ByRef,
        Dictionary<int, IReadOnlyList<AyahText>> ByPage);
}
