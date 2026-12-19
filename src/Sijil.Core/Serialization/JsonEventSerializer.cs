using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sijil.Core.Events;

namespace Sijil.Core.Serialization;

/// <summary>
/// System.Text.Json serializer. Enums are written as names and Arabic is kept readable,
/// so the log files on Drive stay human-readable (and readable by Claude).
/// </summary>
public sealed class JsonEventSerializer : IEventSerializer
{
    internal static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <inheritdoc/>
    public string Serialize(ISijilEvent @event, Type type)
        => JsonSerializer.Serialize(@event, type, Options);

    /// <inheritdoc/>
    public ISijilEvent Deserialize(string payload, Type type)
        => JsonSerializer.Deserialize(payload, type, Options) as ISijilEvent
           ?? throw new JsonException($"Payload could not be read as {type.Name}.");
}
