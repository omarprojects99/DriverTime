using DriverTime.Application;
using DriverTime.Domain;
using Xunit;

namespace DriverTime.Tests;

public class ManagerServiceTests
{
    private static readonly Guid ManagerRestaurantId =
        Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid OtherRestaurantId =
        Guid.Parse("00000000-0000-0000-0000-000000000002");

    [Fact]
    public async Task GetTodayOrders_ReturnsOnlyCurrentRestaurantOrders()
    {
        var repository = CreateRepository();
        repository.Orders.Add((ManagerRestaurantId, NewOrder(ManagerRestaurantId)));
        repository.Orders.Add((OtherRestaurantId, NewOrder(OtherRestaurantId)));

        var orders = await CreateService(repository).GetTodayOrdersAsync();

        var order = Assert.Single(orders);
        Assert.Equal(ManagerRestaurantId, repository.Orders.Single(item => item.Order.Id == order.Id).RestaurantId);
    }

    [Fact]
    public async Task UpdateOrder_FromAnotherRestaurant_FailsAsNotFound()
    {
        var repository = CreateRepository();
        var order = NewOrder(OtherRestaurantId);
        repository.Orders.Add((OtherRestaurantId, order));

        await Assert.ThrowsAsync<ApplicationNotFoundException>(() =>
            CreateService(repository).UpdateOrderAsync(
                order.Id,
                new UpdateOrderRequest("New address", null, null, null)));

        Assert.Equal("Address", order.Address);
    }

    [Fact]
    public async Task AssignOrderDriver_FromAnotherRestaurant_FailsAsNotFound()
    {
        var repository = CreateRepository();
        var order = NewOrder(OtherRestaurantId);
        repository.Orders.Add((OtherRestaurantId, order));

        await Assert.ThrowsAsync<ApplicationNotFoundException>(() =>
            CreateService(repository).AssignOrderDriverAsync(order.Id, Guid.NewGuid()));

        Assert.Null(order.AssignedDriverId);
    }

    [Fact]
    public async Task CancelOrder_FromAnotherRestaurant_FailsAsNotFound()
    {
        var repository = CreateRepository();
        var order = NewOrder(OtherRestaurantId);
        repository.Orders.Add((OtherRestaurantId, order));

        await Assert.ThrowsAsync<ApplicationNotFoundException>(() =>
            CreateService(repository).CancelOrderAsync(order.Id));

        Assert.Equal(OrderStatus.New, order.Status);
    }

    [Fact]
    public async Task AssignDriver_FromAnotherRestaurant_IsRejected()
    {
        var repository = CreateRepository();
        var order = NewOrder(ManagerRestaurantId);
        var otherDriver = new ActiveDriverOption(Guid.NewGuid(), "Other restaurant driver");
        repository.Orders.Add((ManagerRestaurantId, order));
        repository.Drivers.Add((OtherRestaurantId, otherDriver));

        var exception = await Assert.ThrowsAsync<ApplicationRuleException>(() =>
            CreateService(repository).AssignOrderDriverAsync(order.Id, otherDriver.Id));

        Assert.Equal(ApplicationErrorCode.SelectedDriverInactive, exception.Code);
        Assert.Null(order.AssignedDriverId);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(61)]
    public async Task UpdateRestaurantSettings_InvalidPrepMinutes_IsRejected(int prepMinutes)
    {
        var repository = CreateRepository();
        repository.Restaurants.Add(ManagerRestaurantId, new Restaurant
        {
            Id = ManagerRestaurantId,
            Name = "Restaurant"
        });

        var exception = await Assert.ThrowsAsync<ApplicationRangeException>(() =>
            CreateService(repository).UpdateRestaurantSettingsAsync(
                new UpdateRestaurantSettingsRequest("Restaurant", 0, 0, prepMinutes)));
        Assert.Equal(ApplicationErrorCode.PreparationMinutesOutOfRange, exception.Code);
    }

    [Fact]
    public async Task GetRestaurantSettings_UsesCurrentRestaurantOnly()
    {
        var repository = CreateRepository();
        repository.Restaurants.Add(ManagerRestaurantId, new Restaurant
        {
            Id = ManagerRestaurantId,
            Name = "My restaurant",
            NextOrderPrepMinutes = 8
        });
        repository.Restaurants.Add(OtherRestaurantId, new Restaurant
        {
            Id = OtherRestaurantId,
            Name = "Other restaurant",
            NextOrderPrepMinutes = 12
        });

        var settings = await CreateService(repository).GetRestaurantSettingsAsync();

        Assert.Equal("My restaurant", settings.Name);
        Assert.Equal(8, settings.NextOrderPrepMinutes);
    }

    [Fact]
    public async Task CreateOrder_WhenGeocodingFails_KeepsOrderWithoutCoordinates()
    {
        var repository = CreateRepository();
        repository.Restaurants.Add(ManagerRestaurantId, new Restaurant
        {
            Id = ManagerRestaurantId,
            Name = "Restaurant",
            Latitude = 51.5,
            Longitude = 7.4
        });

        var result = await CreateService(repository).CreateOrderAsync(
            new CreateOrderRequest("Unknown address", null, null, null, null));

        var order = Assert.Single(repository.Orders).Order;
        Assert.Equal(order.Id, result.OrderId);
        Assert.False(result.LocationFound);
        Assert.Equal(OpenRouteServiceFailureCategory.NotFound, result.FailureCategory);
        Assert.Null(order.Latitude);
        Assert.Null(order.Longitude);
    }

    [Fact]
    public async Task GetAddressSuggestions_UsesRestaurantBiasCountryAndLimitsToFive()
    {
        var repository = CreateRepository();
        repository.Restaurants.Add(ManagerRestaurantId, new Restaurant
        {
            Id = ManagerRestaurantId,
            Name = "Restaurant",
            Latitude = 51.5483,
            Longitude = 7.5300
        });
        var geocoding = new FakeGeocodingService
        {
            Suggestions = Enumerable.Range(1, 6)
                .Select(index => new AddressSuggestion(
                    $"Suggestion {index}",
                    51.5 + index / 1000d,
                    7.4 + index / 1000d))
                .ToArray()
        };
        var service = new ManagerService(
            CreateCurrentUser(),
            repository,
            TimeProvider.System,
            geocoding,
            new GeocodingSettings("DE"));

        var suggestions = await service.GetAddressSuggestionsAsync("Dortmund");

        Assert.Equal(5, suggestions.Suggestions.Count);
        Assert.Equal("Dortmund", geocoding.LastAddress);
        Assert.Equal("DE", geocoding.LastCountryCode);
        Assert.Equal(new GeoCoordinate(51.5483, 7.5300), geocoding.LastFocus);
    }

    [Theory]
    [InlineData(OrderStatus.Preparing)]
    [InlineData(OrderStatus.Ready)]
    public void Cancel_FromPreparingOrReady_MarksOrderCancelled(OrderStatus status)
    {
        var order = NewOrder(ManagerRestaurantId);
        order.Status = status;

        order.Cancel();

        Assert.Equal(OrderStatus.Cancelled, order.Status);
    }

    [Theory]
    [InlineData(OrderStatus.OnDelivery)]
    [InlineData(OrderStatus.Delivered)]
    [InlineData(OrderStatus.Cancelled)]
    public void Cancel_FromNonCancellableStatus_Throws(OrderStatus status)
    {
        var order = NewOrder(ManagerRestaurantId);
        order.Status = status;

        Assert.Throws<InvalidOperationException>(order.Cancel);
    }

    [Fact]
    public void UpdateDetails_WhenNotNew_Throws()
    {
        var order = NewOrder(ManagerRestaurantId);
        order.Status = OrderStatus.Preparing;

        Assert.Throws<InvalidOperationException>(() =>
            order.UpdateDetails("Changed", null, null, null));
    }

    private static Order NewOrder(Guid restaurantId) => new()
    {
        Id = Guid.NewGuid(),
        RestaurantId = restaurantId,
        Address = "Address",
        CreatedAtUtc = DateTimeOffset.UtcNow
    };

    private static FakeCurrentUser CreateCurrentUser() =>
        new(new CurrentUserInfo("manager-id", ManagerRestaurantId, AppRoles.Manager));

    private static FakeManagerRepository CreateRepository() => new();

    private static ManagerService CreateService(FakeManagerRepository repository) =>
        new(CreateCurrentUser(), repository, TimeProvider.System, new FakeGeocodingService(), new GeocodingSettings("DE"));

    private sealed class FakeCurrentUser(CurrentUserInfo user) : ICurrentUser
    {
        public Task<CurrentUserInfo> GetCurrentUserAsync() => Task.FromResult(user);
    }

    private sealed class FakeGeocodingService : IGeocodingService
    {
        public IReadOnlyList<AddressSuggestion> Suggestions { get; init; } = [];
        public string? LastAddress { get; private set; }
        public string? LastCountryCode { get; private set; }
        public GeoCoordinate? LastFocus { get; private set; }

        public Task<AddressSuggestionsResult> GetSuggestionsAsync(
            string address,
            string countryCode,
            GeoCoordinate? focus,
            CancellationToken cancellationToken = default)
        {
            LastAddress = address;
            LastCountryCode = countryCode;
            LastFocus = focus;
            return Task.FromResult(new AddressSuggestionsResult(Suggestions, null));
        }

        public Task<GeocodingResult> GeocodeAsync(
            string address,
            string countryCode,
            GeoCoordinate? focus,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new GeocodingResult(null, OpenRouteServiceFailureCategory.NotFound));
    }

    private sealed class FakeManagerRepository : IManagerRepository
    {
        public List<(Guid RestaurantId, Order Order)> Orders { get; } = [];
        public List<(Guid RestaurantId, ActiveDriverOption Driver)> Drivers { get; } = [];
        public Dictionary<Guid, Restaurant> Restaurants { get; } = [];

        public Task<IReadOnlyList<ManagerDriverDto>> GetDriversAsync(
            Guid restaurantId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ManagerDriverDto>>([]);

        public Task<ManagerDriverDto> CreateDriverAsync(
            Guid restaurantId,
            string name,
            string email,
            string initialPassword,
            CancellationToken cancellationToken) =>
            Task.FromResult(new ManagerDriverDto(Guid.NewGuid(), name, email, DriverStatus.AtRestaurant, true));

        public Task<bool> UpdateDriverNameAsync(
            Guid restaurantId,
            Guid driverId,
            string name,
            CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<bool> SetDriverActiveAsync(
            Guid restaurantId,
            Guid driverId,
            bool isActive,
            CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<IReadOnlyList<ManagerOrderDto>> GetOrdersAsync(
            Guid restaurantId,
            DateTimeOffset startUtc,
            DateTimeOffset endUtc,
            OrderStatus? status,
            CancellationToken cancellationToken)
        {
            var result = Orders
                .Where(item =>
                    item.RestaurantId == restaurantId &&
                    item.Order.CreatedAtUtc >= startUtc &&
                    item.Order.CreatedAtUtc < endUtc &&
                    (!status.HasValue || item.Order.Status == status))
                .Select(item => new ManagerOrderDto(
                    item.Order.Id,
                    item.Order.Address,
                    item.Order.Latitude,
                    item.Order.Longitude,
                    item.Order.Notes,
                    item.Order.CreatedAtUtc,
                    item.Order.ReadyAtUtc,
                    item.Order.Status,
                    item.Order.AssignedDriverId,
                    null))
                .ToArray();
            return Task.FromResult<IReadOnlyList<ManagerOrderDto>>(result);
        }

        public Task<Order?> FindOrderAsync(
            Guid restaurantId,
            Guid orderId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Orders
                .Where(item => item.RestaurantId == restaurantId)
                .Select(item => item.Order)
                .FirstOrDefault(order => order.Id == orderId));

        public Task<ActiveDriverOption?> FindActiveDriverAsync(
            Guid restaurantId,
            Guid driverId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Drivers
                .Where(item => item.RestaurantId == restaurantId)
                .Select(item => item.Driver)
                .FirstOrDefault(driver => driver.Id == driverId));

        public Task<IReadOnlyList<ActiveDriverOption>> GetActiveDriversAsync(
            Guid restaurantId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ActiveDriverOption>>(Drivers
                .Where(item => item.RestaurantId == restaurantId)
                .Select(item => item.Driver)
                .ToArray());

        public Task AddOrderAsync(Order order, CancellationToken cancellationToken)
        {
            Orders.Add((order.RestaurantId, order));
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<Restaurant?> FindRestaurantAsync(
            Guid restaurantId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Restaurants.GetValueOrDefault(restaurantId));
    }
}
