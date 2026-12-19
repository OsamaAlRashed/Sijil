using System.Text;
using System.Text.Json;
using Sijil.Core.Abstractions;
using Sijil.Core.Events;
using Sijil.Sync.Abstractions;
using Sijil.Sync.Options;

namespace Sijil.Sync.Services;

/// <summary>
/// What a sync run did.
/// </summary>
public sealed record SyncReport(int FilesWritten, int EventsImported);

/// <summary>
/// Syncs the event log through a shared folder, without any server:
/// each device writes only its own files (<c>events/{device}/{yyyy-MM}.jsonl</c>) and reads everyone else's.
/// Because devices never write the same file and imports skip known ids, there's nothing to conflict.
/// </summary>
public sealed class EventLogSync(IEventStore store, IDeviceIdentity device, ISyncTarget target)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<SyncReport> SyncAsync(CancellationToken cancellationToken = default)
    {
        var written = await ExportAsync(cancellationToken);
        var imported = await ImportAsync(cancellationToken);

        return new SyncReport(written, imported);
    }

    /// <summary>
    /// Rewrites this device's monthly files. Personal logs are small, so rewriting is simpler and safer than appending.
    /// </summary>
    private async Task<int> ExportAsync(CancellationToken cancellationToken)
    {
        var mine = await store.ReadAsync(new EventQuery { DeviceId = device.DeviceId }, cancellationToken);
        var months = mine.GroupBy(e => SyncPaths.EventFile(device.DeviceId, e.OccurredAt));

        var written = 0;

        foreach (var month in months)
        {
            var lines = new StringBuilder();

            foreach (var envelope in month)
                lines.AppendLine(JsonSerializer.Serialize(envelope, JsonOptions));

            var content = lines.ToString();

            if (await target.ReadTextAsync(month.Key, cancellationToken) == content)
                continue;

            await target.WriteTextAsync(month.Key, content, cancellationToken);
            written++;
        }

        return written;
    }

    private async Task<int> ImportAsync(CancellationToken cancellationToken)
    {
        var imported = 0;

        foreach (var otherDevice in await target.ListAsync(SyncPaths.Events, cancellationToken))
        {
            if (otherDevice == device.DeviceId)
                continue;

            var folder = $"{SyncPaths.Events}/{otherDevice}";

            foreach (var file in await target.ListAsync(folder, cancellationToken))
            {
                if (!file.EndsWith(".jsonl", StringComparison.Ordinal))
                    continue;

                var content = await target.ReadTextAsync($"{folder}/{file}", cancellationToken);
                if (content is null)
                    continue;

                imported += await store.ImportAsync(Parse(content), cancellationToken);
            }
        }

        return imported;
    }

    /// <summary>Reads JSONL, skipping a damaged line rather than losing the whole file.</summary>
    private static IEnumerable<EventEnvelope> Parse(string content)
    {
        foreach (var line in content.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            EventEnvelope? envelope;

            try
            {
                envelope = JsonSerializer.Deserialize<EventEnvelope>(line, JsonOptions);
            }
            catch (JsonException)
            {
                continue;
            }

            if (envelope is not null)
                yield return envelope;
        }
    }
}
