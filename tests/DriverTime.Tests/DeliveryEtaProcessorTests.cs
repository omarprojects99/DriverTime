using DriverTime.Application;
using DriverTime.Domain;
using Xunit;

namespace DriverTime.Tests;

public sealed class DeliveryEtaProcessorTests
{
    private static readonly Guid RestaurantA =
        Guid.Parse("50000000-0000-0000-0000-000000000001");
    private static readonly DateTimeOffset Now =
        new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Alert_FiresAtPrepThresholdOnlyOnceIncludingAfterProcessorRestart()
    {
        var timeProvider = new MutableTimeProvider(Now);
        var delivery = NewWorkItem(RestaurantA);
        var repository = new FakeEtaRepository(delivery);
        var broadcaster = new FakeBroadcaster();
        var etaService = new FixedEtaService(new DeliveryEtaResult(
            Now.AddMinutes(1),
            Now.AddMinutes(10),
            false,
            Now));
        var processor = CreateProcessor(repository, etaService, broadcaster, timeProvider);

        await processor.ProcessAsync();
        Assert.Empty(broadcaster.Alerts);

        timeProvider.SetUtcNow(Now.AddMinutes(1).AddSeconds(59));
        await processor.ProcessAsync();
        Assert.Empty(broadcaster.Alerts);

        timeProvider.SetUtcNow(Now.AddMinutes(2));
        await processor.ProcessAsync();
        var alert = Assert.Single(broadcaster.Alerts);
        Assert.Equal(RestaurantA, alert.RestaurantId);
        Assert.Equal(
            "Driver Alex is back in about 8 min. Start preparing the next order.",
            alert.Message);

        await processor.ProcessAsync();
        var restartedProcessor = CreateProcessor(repository, etaService, broadcaster, timeProvider);
        await restartedProcessor.ProcessAsync();
        Assert.Single(broadcaster.Alerts);
    }

    [Fact]
    public async Task Alert_IsPublishedOnlyForTheDeliveryRestaurant()
    {
        var restaurantB = Guid.NewGuid();
        var timeProvider = new MutableTimeProvider(Now.AddMinutes(2));
        var repository = new FakeEtaRepository(
            NewWorkItem(RestaurantA),
            NewWorkItem(restaurantB));
        var broadcaster = new FakeBroadcaster();
        var processor = CreateProcessor(
            repository,
            new FixedEtaService(new DeliveryEtaResult(
                null,
                Now.AddMinutes(10),
                false,
                Now)),
            broadcaster,
            timeProvider);

        await processor.ProcessAsync();

        Assert.Equal(
            new[] { RestaurantA, restaurantB }.OrderBy(id => id).ToArray(),
            broadcaster.Alerts.Select(alert => alert.RestaurantId).OrderBy(id => id).ToArray());
    }

    private static DeliveryEtaProcessor CreateProcessor(
        FakeEtaRepository repository,
        IEtaService etaService,
        FakeBroadcaster broadcaster,
        TimeProvider timeProvider) =>
        new(repository, etaService, broadcaster, timeProvider);

    private static DeliveryEtaWorkItem NewWorkItem(Guid restaurantId) =>
        new(
            restaurantId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Alex",
            DriverStatus.OnDelivery,
            DeliveryStatus.Active,
            "Order address",
            new GeoCoordinate(51.51, 7.41),
            new GeoCoordinate(51.5, 7.4),
            new GeoCoordinate(51.505, 7.405),
            Now,
            null,
            null,
            null,
            null,
            8);

    private sealed class FixedEtaService(DeliveryEtaResult result) : IEtaService
    {
        public Task<DeliveryEtaResult> CalculateAsync(
            DeliveryEtaWorkItem delivery,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(result);

        public bool IsRecalculationDue(DateTimeOffset? lastCalculatedAtUtc, DateTimeOffset nowUtc) => true;
    }

    private sealed class FakeEtaRepository(params DeliveryEtaWorkItem[] deliveries) : IDeliveryEtaRepository
    {
        private readonly HashSet<Guid> sentDeliveryIds = [];

        public Task<IReadOnlyList<DeliveryEtaWorkItem>> GetOpenDeliveriesAsync(
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DeliveryEtaWorkItem>>(deliveries);

        public Task SaveEtaAsync(
            Guid deliveryId,
            DeliveryEtaResult result,
            CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> TryClaimEtaRecalculationAsync(
            Guid deliveryId,
            DateTimeOffset startedAtUtc,
            DateTimeOffset dueBeforeUtc,
            CancellationToken cancellationToken) =>
            Task.FromResult(true);

        public Task<bool> TryMarkNextOrderAlertSentAsync(
            Guid deliveryId,
            DateTimeOffset sentAtUtc,
            CancellationToken cancellationToken) =>
            Task.FromResult(sentDeliveryIds.Add(deliveryId));
    }

    private sealed class FakeBroadcaster : ILocationBroadcaster
    {
        public List<DeliveryEtaAlert> Alerts { get; } = [];

        public Task Publish(Guid restaurantId, DriverLocationUpdateDto update) => Task.CompletedTask;

        public Task PublishAlert(Guid restaurantId, DeliveryEtaAlert alert)
        {
            Alerts.Add(alert);
            return Task.CompletedTask;
        }

        public IDisposable Subscribe(Guid restaurantId, Func<DriverLocationUpdateDto, Task> handler) =>
            throw new NotSupportedException();

        public IDisposable SubscribeAlerts(Guid restaurantId, Func<DeliveryEtaAlert, Task> handler) =>
            throw new NotSupportedException();
    }

    private sealed class MutableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset current = now;
        public override DateTimeOffset GetUtcNow() => current;
        public void SetUtcNow(DateTimeOffset value) => current = value;
    }
}
