using Notification.API.Services;

namespace WebhookDemo.Tests;

public class ProcessedEventStoreTests
{
    [Fact]
    public void TryMarkAsProcessed_NewEventId_ReturnsTrue()
    {
        // Arrange
        var store = new ProcessedEventStore();
        var eventId = Guid.NewGuid().ToString();

        // Act
        var result = store.TryMarkAsProcessed(eventId);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void TryMarkAsProcessed_DuplicateEventId_ReturnsFalse()
    {
        // Arrange
        var store = new ProcessedEventStore();
        var eventId = Guid.NewGuid().ToString();

        // Act
        store.TryMarkAsProcessed(eventId);
        var result = store.TryMarkAsProcessed(eventId);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public void TryMarkAsProcessed_DifferentEventIds_ReturnsTrue()
    {
        // Arrange
        var store = new ProcessedEventStore();

        var firstEventId = Guid.NewGuid().ToString();
        var secondEventId = Guid.NewGuid().ToString();

        // Act
        var firstResult = store.TryMarkAsProcessed(firstEventId);
        var secondResult = store.TryMarkAsProcessed(secondEventId);

        // Assert
        Assert.True(firstResult);
        Assert.True(secondResult);
    }
}
