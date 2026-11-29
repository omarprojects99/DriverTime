using DriverTime.Domain;

namespace DriverTime.Application;

public sealed class DriverService(
    ICurrentUser currentUser,
    IDriverRepository repository,
    ILocationBroadcaster locationBroadcaster,
    TimeProvider timeProvider) : IDriverService
{
    public async Task<DriverDashboardDto> GetDashboardAsync(
        CancellationToken cancellationToken = default)
    {
        var (driver, restaurantId) = await GetCurrentDriverAsync(cancellationToken);
        var assignedOrders = await repository.GetAssignedOrdersAsync(
            restaurantId,
            driver.Id,
            cancellationToken);
        var openDelivery = await repository.FindOpenDeliveryAsync(
            restaurantId,
            driver.Id,
            cancellationToken);
        var currentDelivery = openDelivery is null
            ? null
            : new DriverCurrentDeliveryDto(
                openDelivery.Delivery.Id,
                openDelivery.Order.Id,
                openDelivery.Order.Address,
                openDelivery.Order.Notes,
                openDelivery.Delivery.Status,
                openDelivery.Delivery.StartedAtUtc,
                openDelivery.Delivery.DeliveredAtUtc);

        return new DriverDashboardDto(assignedOrders, currentDelivery);
    }

    public async Task StartDeliveryAsync(
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        var (driver, restaurantId) = await GetCurrentDriverAsync(cancellationToken);
        if (await repository.FindOpenDeliveryAsync(restaurantId, driver.Id, cancellationToken) is not null)
        {
            throw new InvalidOperationException("Finish or cancel the current delivery before starting another.");
        }

        var order = await repository.FindAssignedOrderAsync(
            restaurantId,
            driver.Id,
            orderId,
            cancellationToken)
            ?? throw NotFound("Order");

        var previousStatus = order.Status;
        driver.StartDelivery();
        order.MarkOnDelivery();
        var delivery = new Delivery
        {
            Id = Guid.NewGuid(),
            DriverId = driver.Id,
            StartedAtUtc = timeProvider.GetUtcNow(),
            Status = DeliveryStatus.Active
        };
        var deliveryOrder = new DeliveryOrder
        {
            DeliveryId = delivery.Id,
            OrderId = order.Id,
            StopNumber = 1,
            PreviousOrderStatus = previousStatus
        };

        await repository.AddDeliveryAsync(delivery, deliveryOrder, cancellationToken);
        await locationBroadcaster.Publish(
            restaurantId,
            new DriverLocationUpdateDto(
                driver.Id,
                driver.Name,
                delivery.Id,
                null,
                null,
                null,
                order.Latitude,
                order.Longitude,
                driver.Status,
                order.Address,
                delivery.Status));
    }

    public async Task MarkDeliveredAsync(CancellationToken cancellationToken = default)
    {
        var (driver, restaurantId) = await GetCurrentDriverAsync(cancellationToken);
        var state = await RequireOpenDeliveryAsync(driver, restaurantId, cancellationToken);
        driver.MarkDelivered();
        state.Delivery.MarkDelivered(timeProvider.GetUtcNow());
        state.Order.MarkDelivered();
        await repository.SaveChangesAsync(cancellationToken);
        await PublishStatusUpdateAsync(restaurantId, driver, state);
    }

    public async Task MarkReturnedAsync(CancellationToken cancellationToken = default)
    {
        var (driver, restaurantId) = await GetCurrentDriverAsync(cancellationToken);
        var state = await RequireOpenDeliveryAsync(driver, restaurantId, cancellationToken);
        driver.MarkReturned();
        state.Delivery.MarkReturned(timeProvider.GetUtcNow());
        await repository.SaveChangesAsync(cancellationToken);
        await PublishStatusUpdateAsync(restaurantId, driver, state);
    }

    public async Task CancelDeliveryAsync(CancellationToken cancellationToken = default)
    {
        var (driver, restaurantId) = await GetCurrentDriverAsync(cancellationToken);
        var state = await RequireOpenDeliveryAsync(driver, restaurantId, cancellationToken);
        if (state.DeliveryOrder.PreviousOrderStatus is not OrderStatus previousStatus)
        {
            throw new InvalidOperationException("The order's previous status is unavailable; the delivery cannot be cancelled.");
        }

        state.Delivery.Cancel();
        state.Order.RestoreAfterCancelledDelivery(previousStatus);
        driver.CancelDelivery();
        await repository.SaveChangesAsync(cancellationToken);
        await PublishStatusUpdateAsync(restaurantId, driver, state);
    }

    public async Task RecordLocationAsync(
        double latitude,
        double longitude,
        DateTimeOffset timestampUtc,
        CancellationToken cancellationToken = default)
    {
        ValidateCoordinates(latitude, longitude);
        if (timestampUtc.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("The location timestamp must be UTC.", nameof(timestampUtc));
        }

        var nowUtc = timeProvider.GetUtcNow();
        if (timestampUtc > nowUtc.AddMinutes(2) || timestampUtc < nowUtc.AddMinutes(-10))
        {
            throw new ArgumentOutOfRangeException(
                nameof(timestampUtc),
                "The location timestamp must be within 10 minutes in the past and 2 minutes in the future.");
        }

        var (driver, restaurantId) = await GetCurrentDriverAsync(cancellationToken);
        var state = await repository.FindOpenDeliveryAsync(
            restaurantId,
            driver.Id,
            cancellationToken)
            ?? throw new InvalidOperationException("Location can only be recorded during an active delivery.");
        var locationPoint = new LocationPoint
        {
            Id = Guid.NewGuid(),
            DriverId = driver.Id,
            DeliveryId = state.Delivery.Id,
            Latitude = latitude,
            Longitude = longitude,
            TimestampUtc = timestampUtc
        };
        await repository.AddLocationPointAsync(locationPoint, cancellationToken);
        await locationBroadcaster.Publish(
            restaurantId,
            new DriverLocationUpdateDto(
                driver.Id,
                driver.Name,
                state.Delivery.Id,
                locationPoint.Latitude,
                locationPoint.Longitude,
                locationPoint.TimestampUtc,
                state.Order.Latitude,
                state.Order.Longitude,
                driver.Status,
                state.Order.Address,
                state.Delivery.Status));
    }

    private Task PublishStatusUpdateAsync(
        Guid restaurantId,
        Driver driver,
        DriverDeliveryState state) =>
        locationBroadcaster.Publish(
            restaurantId,
            new DriverLocationUpdateDto(
                driver.Id,
                driver.Name,
                state.Delivery.Id,
                null,
                null,
                null,
                state.Order.Latitude,
                state.Order.Longitude,
                driver.Status,
                state.Order.Address,
                state.Delivery.Status));

    private async Task<(Driver Driver, Guid RestaurantId)> GetCurrentDriverAsync(
        CancellationToken cancellationToken)
    {
        var user = await currentUser.GetCurrentUserAsync();
        if (!string.Equals(user.Role, AppRoles.Driver, StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException("Driver access is required.");
        }

        if (string.IsNullOrWhiteSpace(user.UserId) || user.RestaurantId is not Guid restaurantId)
        {
            throw new UnauthorizedAccessException("The signed-in driver has no valid restaurant assignment.");
        }

        var driver = await repository.FindDriverAsync(user.UserId, restaurantId, cancellationToken)
            ?? throw new UnauthorizedAccessException("The signed-in user is not a driver in this restaurant.");
        if (!driver.IsActive)
        {
            throw new UnauthorizedAccessException("This driver account is inactive.");
        }

        return (driver, restaurantId);
    }

    private async Task<DriverDeliveryState> RequireOpenDeliveryAsync(
        Driver driver,
        Guid restaurantId,
        CancellationToken cancellationToken) =>
        await repository.FindOpenDeliveryAsync(restaurantId, driver.Id, cancellationToken)
        ?? throw new InvalidOperationException("There is no active delivery.");

    private static void ValidateCoordinates(double latitude, double longitude)
    {
        if (!double.IsFinite(latitude) || latitude is < -90 or > 90)
        {
            throw new ArgumentOutOfRangeException(nameof(latitude), "Latitude must be between -90 and 90.");
        }

        if (!double.IsFinite(longitude) || longitude is < -180 or > 180)
        {
            throw new ArgumentOutOfRangeException(nameof(longitude), "Longitude must be between -180 and 180.");
        }
    }

    private static KeyNotFoundException NotFound(string entity) =>
        new($"{entity} was not found or is not assigned to this driver.");
}
