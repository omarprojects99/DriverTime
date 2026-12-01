using DriverTime.Application;
using DriverTime.Domain;
using Xunit;

namespace DriverTime.Tests;

public class DriverServiceTests
{
    private static readonly Guid RestaurantId =
        Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid OtherRestaurantId =
        Guid.Parse("10000000-0000-0000-0000-000000000002");
    private static readonly Guid DriverId =
        Guid.Parse("20000000-0000-0000-0000-000000000001");
    private static readonly Guid OtherDriverId =
        Guid.Parse("20000000-0000-0000-0000-000000000002");
    private static readonly DateTimeOffset Now =
        new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Dashboard_OnlyReturnsOrdersAssignedToCurrentDriver()
    {
        var repository = CreateRepository();
        repository.Orders.Add((RestaurantId, NewOrder(DriverId)));
        repository.Orders.Add((RestaurantId, NewOrder(OtherDriverId)));
        repository.Orders.Add((OtherRestaurantId, NewOrder(DriverId)));

        var dashboard = await CreateService(repository).GetDashboardAsync();

        var order = Assert.Single(dashboard.AssignedOrders);
        Assert.Equal(
            DriverId,
            repository.Orders.Single(item => item.Order.Id == order.Id).Order.AssignedDriverId);
    }

    [Fact]
    public async Task StartDelivery_ForAnotherDriversOrder_IsRejected()
    {
        var repository = CreateRepository();
        var otherDriverOrder = NewOrder(OtherDriverId);
        repository.Orders.Add((RestaurantId, otherDriverOrder));

        var exception = await Assert.ThrowsAsync<ApplicationNotFoundException>(() =>
            CreateService(repository).StartDeliveryAsync(otherDriverOrder.Id));
        Assert.Equal(ApplicationErrorCode.AssignedOrderNotFound, exception.Code);

        Assert.Equal(OrderStatus.Ready, otherDriverOrder.Status);
        Assert.Empty(repository.DeliveryStates);
    }

    [Fact]
    public async Task DriverCannotChangeAnotherDriversDelivery()
    {
        var repository = CreateRepository();
        var otherDriverOrder = NewOrder(OtherDriverId);
        var otherState = NewDeliveryState(OtherDriverId, otherDriverOrder);
        repository.DeliveryStates.Add(OtherDriverId, otherState);

        await Assert.ThrowsAsync<ApplicationRuleException>(() =>
            CreateService(repository).MarkDeliveredAsync());
        await Assert.ThrowsAsync<ApplicationRuleException>(() =>
            CreateService(repository).CancelDeliveryAsync());

        Assert.Equal(DeliveryStatus.Active, otherState.Delivery.Status);
        Assert.Equal(OrderStatus.OnDelivery, otherDriverOrder.Status);
    }

    [Fact]
    public async Task OnlyOneOpenDeliveryCanBeStartedPerDriver()
    {
        var repository = CreateRepository();
        var firstOrder = NewOrder(DriverId);
        var secondOrder = NewOrder(DriverId);
        repository.Orders.Add((RestaurantId, firstOrder));
        repository.Orders.Add((RestaurantId, secondOrder));
        var service = CreateService(repository);

        await service.StartDeliveryAsync(firstOrder.Id);
        var exception = await Assert.ThrowsAsync<ApplicationRuleException>(
            () => service.StartDeliveryAsync(secondOrder.Id));

        Assert.Equal(ApplicationErrorCode.DriverMustFinishCurrentDelivery, exception.Code);
        Assert.Single(repository.DeliveryStates);
        Assert.Equal(OrderStatus.Ready, secondOrder.Status);
    }

    [Fact]
    public async Task DeliveryTransitions_UpdateDeliveryOrderAndDriverStatuses()
    {
        var repository = CreateRepository();
        var order = NewOrder(DriverId);
        repository.Orders.Add((RestaurantId, order));
        var service = CreateService(repository);

        await service.StartDeliveryAsync(order.Id);
        Assert.Equal(DeliveryStatus.Active, repository.DeliveryStates[DriverId].Delivery.Status);
        Assert.Equal(OrderStatus.OnDelivery, order.Status);
        Assert.Equal(DriverStatus.OnDelivery, repository.Drivers[DriverId].Status);
        Assert.Equal(DeliveryStatus.Active, Assert.Single(repository.Broadcaster.Updates).Update.DeliveryStatus);

        await service.MarkDeliveredAsync();
        Assert.Equal(DeliveryStatus.Delivered, repository.DeliveryStates[DriverId].Delivery.Status);
        Assert.Equal(OrderStatus.Delivered, order.Status);
        Assert.Equal(DriverStatus.Returning, repository.Drivers[DriverId].Status);
        Assert.Equal(DeliveryStatus.Delivered, repository.Broadcaster.Updates[^1].Update.DeliveryStatus);

        await service.MarkReturnedAsync();
        Assert.Equal(DeliveryStatus.Completed, repository.DeliveryStates[DriverId].Delivery.Status);
        Assert.Equal(DriverStatus.AtRestaurant, repository.Drivers[DriverId].Status);
        Assert.Equal(DeliveryStatus.Completed, repository.Broadcaster.Updates[^1].Update.DeliveryStatus);
        Assert.Null((await service.GetDashboardAsync()).CurrentDelivery);
    }

    [Theory]
    [InlineData(OrderStatus.New)]
    [InlineData(OrderStatus.Preparing)]
    [InlineData(OrderStatus.Ready)]
    public async Task CancelDelivery_RestoresOriginalAssignableOrderStatus(OrderStatus previousStatus)
    {
        var repository = CreateRepository();
        var order = NewOrder(DriverId, previousStatus);
        repository.Orders.Add((RestaurantId, order));
        var service = CreateService(repository);

        await service.StartDeliveryAsync(order.Id);
        await service.CancelDeliveryAsync();

        Assert.Equal(previousStatus, order.Status);
        Assert.Equal(DeliveryStatus.Cancelled, repository.DeliveryStates[DriverId].Delivery.Status);
        Assert.Equal(DriverStatus.AtRestaurant, repository.Drivers[DriverId].Status);
        Assert.Equal(DeliveryStatus.Cancelled, repository.Broadcaster.Updates[^1].Update.DeliveryStatus);
        Assert.Single((await service.GetDashboardAsync()).AssignedOrders);
    }

    [Fact]
    public async Task RecordLocation_WithoutOwnOpenDelivery_IsRejected()
    {
        var repository = CreateRepository();
        var otherOrder = NewOrder(OtherDriverId);
        repository.DeliveryStates.Add(OtherDriverId, NewDeliveryState(OtherDriverId, otherOrder));

        await Assert.ThrowsAsync<ApplicationRuleException>(() =>
            CreateService(repository).RecordLocationAsync(47.6, -122.3, Now));

        Assert.Empty(repository.LocationPoints);
    }

    [Theory]
    [InlineData(91, 0)]
    [InlineData(-91, 0)]
    [InlineData(0, 181)]
    [InlineData(0, -181)]
    public async Task RecordLocation_WithOutOfRangeCoordinates_IsRejected(double latitude, double longitude)
    {
        var repository = CreateRepository();
        AddCurrentDelivery(repository);

        await Assert.ThrowsAsync<ApplicationRangeException>(() =>
            CreateService(repository).RecordLocationAsync(latitude, longitude, Now));

        Assert.Empty(repository.LocationPoints);
    }

    [Fact]
    public async Task RecordLocation_WithNonFiniteCoordinates_IsRejected()
    {
        var repository = CreateRepository();
        AddCurrentDelivery(repository);

        await Assert.ThrowsAsync<ApplicationRangeException>(() =>
            CreateService(repository).RecordLocationAsync(double.NaN, 0, Now));
    }

    [Theory]
    [InlineData(121_000)]
    [InlineData(-601_000)]
    public async Task RecordLocation_WithTimestampOutsideAllowedWindow_IsRejected(long offsetMilliseconds)
    {
        var repository = CreateRepository();
        AddCurrentDelivery(repository);
        var timestamp = Now.AddMilliseconds(offsetMilliseconds);

        await Assert.ThrowsAsync<ApplicationRangeException>(() =>
            CreateService(repository).RecordLocationAsync(47.6, -122.3, timestamp));

        Assert.Empty(repository.LocationPoints);
    }

    [Fact]
    public async Task RecordLocation_WithNonUtcTimestamp_IsRejected()
    {
        var repository = CreateRepository();
        AddCurrentDelivery(repository);
        var timestamp = new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.FromHours(1));

        await Assert.ThrowsAsync<ApplicationValidationException>(() =>
            CreateService(repository).RecordLocationAsync(47.6, -122.3, timestamp));
    }

    [Fact]
    public async Task RecordLocation_DuringActiveOrReturningDelivery_SavesForCurrentDriver()
    {
        var repository = CreateRepository();
        var order = NewOrder(DriverId);
        var state = NewDeliveryState(DriverId, order);
        state.Delivery.Status = DeliveryStatus.Delivered;
        repository.DeliveryStates.Add(DriverId, state);

        await CreateService(repository).RecordLocationAsync(47.6, -122.3, Now);

        var point = Assert.Single(repository.LocationPoints);
        Assert.Equal(DriverId, point.DriverId);
        Assert.Equal(state.Delivery.Id, point.DeliveryId);
        Assert.Equal(Now, point.TimestampUtc);
        Assert.Equal(Now, repository.Broadcaster.Updates[^1].Update.TimestampUtc);
    }

    private static FakeDriverRepository CreateRepository() => new();

    private static DriverService CreateService(FakeDriverRepository repository) =>
        new(
            new FakeCurrentUser(new CurrentUserInfo("driver-user", RestaurantId, AppRoles.Driver)),
            repository,
            repository.Broadcaster,
            new FixedTimeProvider(Now));

    private static Order NewOrder(Guid assignedDriverId, OrderStatus status = OrderStatus.Ready) => new()
    {
        Id = Guid.NewGuid(),
        RestaurantId = RestaurantId,
        Address = "1 Delivery Way",
        Notes = "Leave at the door",
        AssignedDriverId = assignedDriverId,
        CreatedAtUtc = Now,
        Status = status
    };

    private static DriverDeliveryState NewDeliveryState(Guid driverId, Order order)
    {
        var delivery = new Delivery
        {
            Id = Guid.NewGuid(),
            DriverId = driverId,
            StartedAtUtc = Now.AddMinutes(-1),
            Status = DeliveryStatus.Active
        };
        var link = new DeliveryOrder
        {
            DeliveryId = delivery.Id,
            OrderId = order.Id,
            StopNumber = 1,
            PreviousOrderStatus = OrderStatus.Ready
        };
        order.Status = OrderStatus.OnDelivery;
        return new DriverDeliveryState(delivery, link, order);
    }

    private static void AddCurrentDelivery(FakeDriverRepository repository)
    {
        var order = NewOrder(DriverId);
        repository.DeliveryStates.Add(DriverId, NewDeliveryState(DriverId, order));
    }

    private sealed class FakeCurrentUser(CurrentUserInfo user) : ICurrentUser
    {
        public Task<CurrentUserInfo> GetCurrentUserAsync() => Task.FromResult(user);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeDriverRepository : IDriverRepository
    {
        public Dictionary<Guid, Driver> Drivers { get; } = new()
        {
            [DriverId] = new Driver
            {
                Id = DriverId,
                UserId = "driver-user",
                RestaurantId = RestaurantId
            },
            [OtherDriverId] = new Driver
            {
                Id = OtherDriverId,
                UserId = "other-driver-user",
                RestaurantId = RestaurantId
            }
        };

        public List<(Guid RestaurantId, Order Order)> Orders { get; } = [];
        public Dictionary<Guid, DriverDeliveryState> DeliveryStates { get; } = [];
        public List<LocationPoint> LocationPoints { get; } = [];
        public FakeLocationBroadcaster Broadcaster { get; } = new();

        public Task<Driver?> FindDriverAsync(
            string userId,
            Guid restaurantId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Drivers.Values.FirstOrDefault(driver =>
                driver.UserId == userId &&
                driver.RestaurantId == restaurantId));

        public Task<IReadOnlyList<DriverOrderDto>> GetAssignedOrdersAsync(
            Guid restaurantId,
            Guid driverId,
            CancellationToken cancellationToken)
        {
            IReadOnlyList<DriverOrderDto> results = Orders
                .Where(item =>
                    item.RestaurantId == restaurantId &&
                    item.Order.AssignedDriverId == driverId &&
                    item.Order.Status is not (OrderStatus.OnDelivery or OrderStatus.Delivered or OrderStatus.Cancelled))
                .Select(item => new DriverOrderDto(
                    item.Order.Id,
                    item.Order.Address,
                    item.Order.Notes,
                    item.Order.Status))
                .ToArray();
            return Task.FromResult(results);
        }

        public Task<Order?> FindAssignedOrderAsync(
            Guid restaurantId,
            Guid driverId,
            Guid orderId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Orders
                .Where(item =>
                    item.RestaurantId == restaurantId &&
                    item.Order.AssignedDriverId == driverId)
                .Select(item => item.Order)
                .FirstOrDefault(order =>
                    order.Id == orderId &&
                    order.Status is not (OrderStatus.OnDelivery or OrderStatus.Delivered or OrderStatus.Cancelled)));

        public Task<DriverDeliveryState?> FindOpenDeliveryAsync(
            Guid restaurantId,
            Guid driverId,
            CancellationToken cancellationToken)
        {
            var state = DeliveryStates.GetValueOrDefault(driverId);
            return Task.FromResult(
                state is not null &&
                state.Order.RestaurantId == restaurantId &&
                state.Delivery.Status is DeliveryStatus.Active or DeliveryStatus.Delivered
                    ? state
                    : null);
        }

        public Task AddDeliveryAsync(
            Delivery delivery,
            DeliveryOrder deliveryOrder,
            CancellationToken cancellationToken)
        {
            var order = Orders
                .Select(item => item.Order)
                .Single(item => item.Id == deliveryOrder.OrderId);
            DeliveryStates.Add(delivery.DriverId, new DriverDeliveryState(delivery, deliveryOrder, order));
            return Task.CompletedTask;
        }

        public Task AddLocationPointAsync(
            LocationPoint locationPoint,
            CancellationToken cancellationToken)
        {
            LocationPoints.Add(locationPoint);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeLocationBroadcaster : ILocationBroadcaster
    {
        public List<(Guid RestaurantId, DriverLocationUpdateDto Update)> Updates { get; } = [];

        public Task Publish(Guid restaurantId, DriverLocationUpdateDto update)
        {
            Updates.Add((restaurantId, update));
            return Task.CompletedTask;
        }

        public Task PublishAlert(Guid restaurantId, DeliveryEtaAlert alert) => Task.CompletedTask;

        public IDisposable Subscribe(Guid restaurantId, Func<DriverLocationUpdateDto, Task> handler) =>
            throw new NotSupportedException();

        public IDisposable SubscribeAlerts(Guid restaurantId, Func<DeliveryEtaAlert, Task> handler) =>
            throw new NotSupportedException();
    }
}
