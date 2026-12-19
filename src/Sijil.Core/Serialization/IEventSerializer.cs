using Sijil.Core.Events;

namespace Sijil.Core.Serialization;

/// <summary>
/// Turns events into payloads for the log and back.
/// </summary>
public interface IEventSerializer
{
    string Serialize(ISijilEvent @event, Type type);

    ISijilEvent Deserialize(string payload, Type type);
}
