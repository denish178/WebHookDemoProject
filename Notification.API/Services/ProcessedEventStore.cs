using System.Collections.Concurrent;

namespace Notification.API.Services;

public class ProcessedEventStore
{
    private readonly ConcurrentDictionary<string, byte> _processedEvents = new();

    public bool TryMarkAsProcessed(string eventId)
    {
        return _processedEvents.TryAdd(eventId, 0);
    }
}
