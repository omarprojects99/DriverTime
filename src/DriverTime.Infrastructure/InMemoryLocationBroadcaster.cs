using DriverTime.Application;
using Microsoft.Extensions.Logging;

namespace DriverTime.Infrastructure;

public sealed class InMemoryLocationBroadcaster(
    ILogger<InMemoryLocationBroadcaster> logger) : ILocationBroadcaster
{
    private readonly object _sync = new();
    private readonly Dictionary<Guid, Dictionary<long, Func<DriverLocationUpdateDto, Task>>> _subscribers = [];
    private long _nextSubscriptionId;

    public IDisposable Subscribe(
        Guid restaurantId,
        Func<DriverLocationUpdateDto, Task> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        var subscriptionId = Interlocked.Increment(ref _nextSubscriptionId);

        lock (_sync)
        {
            if (!_subscribers.TryGetValue(restaurantId, out var restaurantSubscribers))
            {
                restaurantSubscribers = [];
                _subscribers.Add(restaurantId, restaurantSubscribers);
            }

            restaurantSubscribers.Add(subscriptionId, handler);
        }

        return new Subscription(this, restaurantId, subscriptionId);
    }

    public async Task Publish(Guid restaurantId, DriverLocationUpdateDto update)
    {
        Func<DriverLocationUpdateDto, Task>[] handlers;
        lock (_sync)
        {
            handlers = _subscribers.TryGetValue(restaurantId, out var restaurantSubscribers)
                ? restaurantSubscribers.Values.ToArray()
                : [];
        }

        foreach (var handler in handlers)
        {
            try
            {
                await handler(update);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "A live-location subscriber failed for restaurant {RestaurantId}.", restaurantId);
            }
        }
    }

    private void Unsubscribe(Guid restaurantId, long subscriptionId)
    {
        lock (_sync)
        {
            if (!_subscribers.TryGetValue(restaurantId, out var restaurantSubscribers))
            {
                return;
            }

            restaurantSubscribers.Remove(subscriptionId);
            if (restaurantSubscribers.Count == 0)
            {
                _subscribers.Remove(restaurantId);
            }
        }
    }

    private sealed class Subscription(
        InMemoryLocationBroadcaster owner,
        Guid restaurantId,
        long subscriptionId) : IDisposable
    {
        private InMemoryLocationBroadcaster? _owner = owner;

        public void Dispose() =>
            Interlocked.Exchange(ref _owner, null)?.Unsubscribe(restaurantId, subscriptionId);
    }
}
