using Microsoft.Extensions.DependencyInjection;
using Sijil.Core.Abstractions;
using Sijil.Core.Events;
using Sijil.Core.Exceptions;
using Sijil.Tests.Shared;

namespace Sijil.Core.Tests;

[SijilEvent("test.happened")]
public sealed record TestHappened(string Text) : ISijilEvent;

public class EventStoreTests
{
    private static readonly DateTimeOffset Now = FakeDateTimeProvider.At(2026, 12, 19, 15, 41);

    private static (IEventStore Store, FakeDateTimeProvider Clock) CreateStore(string deviceId = "phone")
    {
        // Only the event under test: the invalid types below must stay out of the registry.
        var (services, clock) = TestHost.Create(Now,
            s => s.AddSingleton(new EventTypeRegistry().Register<TestHappened>()),
            deviceId);

        return (services.GetRequiredService<IEventStore>(), clock);
    }

    [Fact]
    public async Task AppendAsync_ShouldStampEnvelope_WhenEventIsRegistered()
    {
        // Arrange
        var (store, _) = CreateStore();

        // Act
        var result = await store.AppendAsync(new TestHappened("صلاة العصر"));

        // Assert
        Assert.True(result.IsSucceeded);
        Assert.Equal("test.happened", result.Value.Type);
        Assert.Equal("test", result.Value.Stream);
        Assert.Equal("phone", result.Value.DeviceId);
        Assert.Equal(Now, result.Value.OccurredAt);
        Assert.Contains("صلاة العصر", result.Value.Payload);
    }

    [Fact]
    public async Task ReadAsync_ShouldReturnTypedEventsInOrder()
    {
        // Arrange
        var (store, clock) = CreateStore();
        await store.AppendAsync(new TestHappened("first"));
        clock.Advance(TimeSpan.FromMinutes(1));
        await store.AppendAsync(new TestHappened("second"));

        // Act
        var events = await store.ReadAsync<TestHappened>();

        // Assert
        Assert.Equal(["first", "second"], events.Select(e => e.Event.Text));
    }

    [Fact]
    public async Task ImportAsync_ShouldBeIdempotent_WhenSameEnvelopesArriveTwice()
    {
        // Arrange
        var (phone, _) = CreateStore("phone");
        var (laptop, _) = CreateStore("laptop");
        await phone.AppendAsync(new TestHappened("from phone"));
        var envelopes = await phone.ReadAsync(EventQuery.All);

        // Act
        var first = await laptop.ImportAsync(envelopes);
        var second = await laptop.ImportAsync(envelopes);

        // Assert
        Assert.Equal(1, first);
        Assert.Equal(0, second);
        Assert.Single(await laptop.ReadAsync<TestHappened>());
    }

    [Fact]
    public async Task ReadEventsAsync_ShouldSkipUnknownTypes_WhenANewerDeviceWroteThem()
    {
        // Arrange
        var (store, _) = CreateStore();
        await store.AppendAsync(new TestHappened("known"));
        var future = new EventEnvelope(Guid.CreateVersion7(), "test.from_the_future", 1, "test", Now, "tablet", "{}");
        await store.ImportAsync([future]);

        // Act
        var replayed = await store.ReadEventsAsync(EventQuery.ForStream("test"));
        var raw = await store.ReadAsync(EventQuery.ForStream("test"));

        // Assert
        Assert.Single(replayed);
        Assert.Equal(2, raw.Count);
    }

    [Fact]
    public async Task AppendAsync_ShouldRaiseEventRecorded()
    {
        // Arrange
        var (store, _) = CreateStore();
        EventEnvelope? raised = null;
        store.EventRecorded += (_, envelope) => raised = envelope;

        // Act
        await store.AppendAsync(new TestHappened("x"));

        // Assert
        Assert.NotNull(raised);
    }

    [Fact]
    public void Registry_ShouldReject_TwoTypesWithTheSameName()
    {
        // Arrange
        var registry = new EventTypeRegistry().Register<TestHappened>();

        // Act & Assert
        Assert.Throws<InvalidEventTypeException>(() => registry.Register<DuplicateName>());
    }

    [Fact]
    public void Registry_ShouldReject_NamesWithoutAStream()
    {
        Assert.Throws<InvalidEventTypeException>(() => new EventTypeRegistry().Register<NoStream>());
    }

    [SijilEvent("test.happened")]
    private sealed record DuplicateName : ISijilEvent;

    [SijilEvent("nostream")]
    private sealed record NoStream : ISijilEvent;
}
