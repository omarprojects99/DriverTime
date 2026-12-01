using DriverTime.Application;
using DriverTime.Domain;
using DriverTime.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DriverTime.Tests;

public sealed class LiveDashboardTests
{
    private static readonly Guid RestaurantA =
        Guid.Parse("30000000-0000-0000-0000-000000000001");
    private static readonly Guid RestaurantB =
        Guid.Parse("30000000-0000-0000-0000-000000000002");
    private static readonly Guid DriverA =
        Guid.Parse("40000000-0000-0000-0000-000000000001");
    private static readonly Guid DriverB =
        Guid.Parse("40000000-0000-0000-0000-000000000002");
    private static readonly DateTimeOffset Now =
        new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Broadcaster_DeliversOnlyToSubscribersOfPublishedRestaurant()
    {
        var broadcaster = CreateBroadcaster();
        var receivedA = new List<DriverLocationUpdateDto>();
        var receivedB = new List<DriverLocationUpdateDto>();
        using var subscriptionA = broadcaster.Subscribe(
            RestaurantA,
            update =>
            {
                receivedA.Add(update);
                return Task.CompletedTask;
            });
        using var subscriptionB = broadcaster.Subscribe(
            RestaurantB,
            update =>
            {
                receivedB.Add(update);
                return Task.CompletedTask;
            });
        var update = NewUpdate(DriverA);

        await broadcaster.Publish(RestaurantA, update);

        Assert.Equal(update, Assert.Single(receivedA));
        Assert.Empty(receivedB);
    }

    [Fact]
    public async Task Broadcaster_UnsubscribeStopsFutureUpdates()
    {
        var broadcaster = CreateBroadcaster();
        var received = new List<DriverLocationUpdateDto>();
        var subscription = broadcaster.Subscribe(
            RestaurantA,
            update =>
            {
                received.Add(update);
                return Task.CompletedTask;
            });

        subscription.Dispose();
        await broadcaster.Publish(RestaurantA, NewUpdate(DriverA));

        Assert.Empty(received);
    }

    [Fact]
    public async Task AlertBroadcaster_DeliversOnlyToSubscribersOfPublishedRestaurant()
    {
        var broadcaster = CreateBroadcaster();
        var receivedA = new List<DeliveryEtaAlert>();
        var receivedB = new List<DeliveryEtaAlert>();
        using var subscriptionA = broadcaster.SubscribeAlerts(
            RestaurantA,
            alert =>
            {
                receivedA.Add(alert);
                return Task.CompletedTask;
            });
        using var subscriptionB = broadcaster.SubscribeAlerts(
            RestaurantB,
            alert =>
            {
                receivedB.Add(alert);
                return Task.CompletedTask;
            });
        var alert = new DeliveryEtaAlert(RestaurantA, Guid.NewGuid(), "Test Driver", 8);

        await broadcaster.PublishAlert(RestaurantA, alert);

        Assert.Equal(alert, Assert.Single(receivedA));
        Assert.Empty(receivedB);
    }

    [Fact]
    public async Task Broadcaster_ContinuesAfterSubscriberThrows()
    {
        var broadcaster = CreateBroadcaster();
        var received = false;
        using var failingSubscription = broadcaster.Subscribe(
            RestaurantA,
            _ => throw new InvalidOperationException("subscriber failure"));
        using var workingSubscription = broadcaster.Subscribe(
            RestaurantA,
            _ =>
            {
                received = true;
                return Task.CompletedTask;
            });

        await broadcaster.Publish(RestaurantA, NewUpdate(DriverA));

        Assert.True(received);
    }

    [Fact]
    public async Task ManagerSnapshot_OnlyReturnsTheCurrentManagersRestaurant()
    {
        var repository = new FakeManagerDashboardRepository();
        repository.Snapshots.Add(RestaurantA, NewRepositorySnapshot(RestaurantA, DriverA));
        repository.Snapshots.Add(RestaurantB, NewRepositorySnapshot(RestaurantB, DriverB));
        var service = new ManagerDashboardService(
            new FakeCurrentUser(new CurrentUserInfo("manager-a", RestaurantA, AppRoles.Manager)),
            repository,
            new FixedTimeProvider(Now));

        var snapshot = await service.GetLiveSnapshotAsync();

        Assert.Equal(RestaurantA, repository.LastRequestedRestaurantId);
        Assert.Equal(RestaurantA, snapshot.RestaurantId);
        Assert.Equal("Restaurant " + RestaurantA.ToString("N"), snapshot.Restaurant.Name);
        Assert.Equal(DriverA, Assert.Single(snapshot.Drivers).DriverId);
    }

    [Fact]
    public async Task ManagerSnapshot_RejectsNonManagerRole()
    {
        var repository = new FakeManagerDashboardRepository();
        var service = new ManagerDashboardService(
            new FakeCurrentUser(new CurrentUserInfo("driver", RestaurantA, AppRoles.Driver)),
            repository,
            new FixedTimeProvider(Now));

        var exception = await Assert.ThrowsAsync<ApplicationAuthorizationException>(
            () => service.GetLiveSnapshotAsync());
        Assert.Equal(ApplicationErrorCode.ManagerRoleRequired, exception.Code);
        Assert.Null(repository.LastRequestedRestaurantId);
    }

    [Theory]
    [InlineData(59, DriverSignalState.Live)]
    [InlineData(60, DriverSignalState.NoSignal)]
    [InlineData(61, DriverSignalState.NoSignal)]
    public void SignalState_ChangesAtSixtySeconds(int ageSeconds, DriverSignalState expected)
    {
        var state = ManagerDashboardService.GetSignalState(
            Now.AddSeconds(-ageSeconds),
            new FixedTimeProvider(Now).GetUtcNow());

        Assert.Equal(expected, state);
    }

    [Fact]
    public void SignalState_WithNoLocation_IsNoSignal()
    {
        Assert.Equal(DriverSignalState.NoSignal, ManagerDashboardService.GetSignalState(null, Now));
    }

    [Fact]
    public async Task RetentionService_DeletesOnlyPointsOlderThanConfiguredWindow()
    {
        var repository = new FakeRetentionRepository(
        [
            Now.AddDays(-31),
            Now.AddDays(-30),
            Now.AddDays(-29)
        ]);
        var service = new LocationPointRetentionService(repository, new FixedTimeProvider(Now));

        var deletedCount = await service.DeleteExpiredAsync(30);

        Assert.Equal(1, deletedCount);
        Assert.Equal(
            [Now.AddDays(-30), Now.AddDays(-29)],
            repository.RemainingTimestamps);
        Assert.Equal(Now.AddDays(-30), repository.LastCutoffUtc);
    }

    private static InMemoryLocationBroadcaster CreateBroadcaster() =>
        new(NullLogger<InMemoryLocationBroadcaster>.Instance);

    private static DriverLocationUpdateDto NewUpdate(Guid driverId) =>
        new(
            driverId,
            "Driver",
            Guid.NewGuid(),
            47.6,
            -122.3,
            Now,
            47.61,
            -122.31,
            DriverStatus.OnDelivery,
            "Delivery address",
            DeliveryStatus.Active);

    private static ManagerDashboardRepositorySnapshot NewRepositorySnapshot(
        Guid restaurantId,
        Guid driverId) =>
        new(
            new ManagerRestaurantDto(
                restaurantId,
                "Restaurant " + restaurantId.ToString("N"),
                47.6,
                -122.3),
            [
                new ManagerDriverLiveRecord(
                    driverId,
                    Guid.NewGuid(),
                    "Driver",
                    DriverStatus.OnDelivery,
                    "Delivery address",
                    47.61,
                    -122.31,
                    47.62,
                    -122.32,
                    Now.AddSeconds(-10))
            ]);

    private sealed class FakeCurrentUser(CurrentUserInfo user) : ICurrentUser
    {
        public Task<CurrentUserInfo> GetCurrentUserAsync() => Task.FromResult(user);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeManagerDashboardRepository : IManagerDashboardRepository
    {
        public Dictionary<Guid, ManagerDashboardRepositorySnapshot> Snapshots { get; } = [];
        public Guid? LastRequestedRestaurantId { get; private set; }

        public Task<ManagerDashboardRepositorySnapshot?> GetLiveSnapshotAsync(
            Guid restaurantId,
            CancellationToken cancellationToken)
        {
            LastRequestedRestaurantId = restaurantId;
            return Task.FromResult(Snapshots.GetValueOrDefault(restaurantId));
        }
    }

    private sealed class FakeRetentionRepository(IEnumerable<DateTimeOffset> timestamps)
        : ILocationPointRetentionRepository
    {
        public List<DateTimeOffset> RemainingTimestamps { get; } = timestamps.ToList();
        public DateTimeOffset? LastCutoffUtc { get; private set; }

        public Task<int> DeleteOlderThanAsync(
            DateTimeOffset cutoffUtc,
            CancellationToken cancellationToken)
        {
            LastCutoffUtc = cutoffUtc;
            var oldTimestamps = RemainingTimestamps
                .Where(timestamp => timestamp < cutoffUtc)
                .ToArray();
            foreach (var oldTimestamp in oldTimestamps)
            {
                RemainingTimestamps.Remove(oldTimestamp);
            }

            return Task.FromResult(oldTimestamps.Length);
        }
    }
}
