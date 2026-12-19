using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sijil.Core.Abstractions;
using Sijil.Core.Events;
using Sijil.Core.Serialization;
using Sijil.Core.Stores;

namespace Sijil.Storage.Sqlite;

/// <summary>
/// The event log in a single SQLite file on the device. One table, append-only.
/// </summary>
public sealed class SqliteEventStore : EventStoreBase
{
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS events (
            id          TEXT    NOT NULL PRIMARY KEY,
            type        TEXT    NOT NULL,
            version     INTEGER NOT NULL,
            stream      TEXT    NOT NULL,
            occurred_at INTEGER NOT NULL,  -- unix milliseconds (UTC), for ordering and ranges
            offset_min  INTEGER NOT NULL,  -- the user's UTC offset when it happened
            device_id   TEXT    NOT NULL,
            payload     TEXT    NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_events_stream_time ON events (stream, occurred_at);
        CREATE INDEX IF NOT EXISTS ix_events_device ON events (device_id);
        PRAGMA journal_mode = WAL;
        """;

    private readonly string _connectionString;
    private readonly SemaphoreSlim _initialized = new(1, 1);
    private bool _ready;

    public SqliteEventStore(
        SqliteEventStoreOptions options,
        EventTypeRegistry registry,
        IEventSerializer serializer,
        IDateTimeProvider dateTimeProvider,
        IDeviceIdentity device)
        : base(registry, serializer, dateTimeProvider, device)
    {
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = options.DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
        }.ToString();
    }

    /// <inheritdoc/>
    protected override async Task SaveAsync(EventEnvelope envelope, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await InsertAsync(connection, null, envelope, ignoreExisting: false, cancellationToken);
    }

    /// <inheritdoc/>
    protected override async Task<IReadOnlyList<EventEnvelope>> QueryAsync(EventQuery query, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        var filters = new List<string>();

        void Filter(string column, string op, string name, object? value)
        {
            if (value is null)
                return;

            filters.Add($"{column} {op} ${name}");
            command.Parameters.AddWithValue("$" + name, value);
        }

        Filter("stream", "=", "stream", query.Stream);
        Filter("type", "=", "type", query.Type);
        Filter("device_id", "=", "device", query.DeviceId);
        Filter("occurred_at", ">=", "from", query.From?.ToUnixTimeMilliseconds());
        Filter("occurred_at", "<", "to", query.To?.ToUnixTimeMilliseconds());

        command.CommandText =
            "SELECT id, type, version, stream, occurred_at, offset_min, device_id, payload FROM events"
            + (filters.Count > 0 ? " WHERE " + string.Join(" AND ", filters) : string.Empty)
            + " ORDER BY occurred_at, rowid";

        var result = new List<EventEnvelope>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            var offset = TimeSpan.FromMinutes(reader.GetInt32(5));

            result.Add(new EventEnvelope(
                Id: Guid.Parse(reader.GetString(0)),
                Type: reader.GetString(1),
                Version: reader.GetInt32(2),
                Stream: reader.GetString(3),
                OccurredAt: DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(4)).ToOffset(offset),
                DeviceId: reader.GetString(6),
                Payload: reader.GetString(7)));
        }

        return result;
    }

    /// <inheritdoc/>
    protected override async Task<IReadOnlyList<EventEnvelope>> SaveMissingAsync(
        IReadOnlyList<EventEnvelope> envelopes,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        var saved = new List<EventEnvelope>();

        foreach (var envelope in envelopes)
        {
            if (await InsertAsync(connection, transaction, envelope, ignoreExisting: true, cancellationToken))
                saved.Add(envelope);
        }

        await transaction.CommitAsync(cancellationToken);

        return saved;
    }

    private static async Task<bool> InsertAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        EventEnvelope envelope,
        bool ignoreExisting,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"""
            INSERT {(ignoreExisting ? "OR IGNORE " : "")}INTO events (id, type, version, stream, occurred_at, offset_min, device_id, payload)
            VALUES ($id, $type, $version, $stream, $at, $offset, $device, $payload)
            """;

        command.Parameters.AddWithValue("$id", envelope.Id.ToString());
        command.Parameters.AddWithValue("$type", envelope.Type);
        command.Parameters.AddWithValue("$version", envelope.Version);
        command.Parameters.AddWithValue("$stream", envelope.Stream);
        command.Parameters.AddWithValue("$at", envelope.OccurredAt.ToUnixTimeMilliseconds());
        command.Parameters.AddWithValue("$offset", (int)envelope.OccurredAt.Offset.TotalMinutes);
        command.Parameters.AddWithValue("$device", envelope.DeviceId);
        command.Parameters.AddWithValue("$payload", envelope.Payload);

        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        if (!_ready)
            await EnsureSchemaAsync(connection, cancellationToken);

        return connection;
    }

    private async Task EnsureSchemaAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await _initialized.WaitAsync(cancellationToken);

        try
        {
            if (_ready)
                return;

            await using var command = connection.CreateCommand();
            command.CommandText = Schema;
            await command.ExecuteNonQueryAsync(cancellationToken);

            _ready = true;
        }
        finally
        {
            _initialized.Release();
        }
    }
}

/// <summary>
/// Where the SQLite file lives.
/// </summary>
public sealed record SqliteEventStoreOptions(string DatabasePath);

/// <summary>
/// Extension methods to keep the event log in SQLite.
/// </summary>
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSijilSqliteStore(this IServiceCollection services, string databasePath)
    {
        services.TryAddSingleton(new SqliteEventStoreOptions(databasePath));
        services.Replace(ServiceDescriptor.Singleton<IEventStore, SqliteEventStore>());

        return services;
    }
}
