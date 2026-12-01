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
            throw new ApplicationRuleException(ApplicationErrorCode.DriverMustFinishCurrentDelivery);
        }

        var order = await repository.FindAssignedOrderAsync(
            restaurantId,
            driver.Id,
            orderId,
            cancellationToken)
            ?? throw new ApplicationNotFoundException(ApplicationErrorCode.AssignedOrderNotFound);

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
            throw new ApplicationRuleException(ApplicationErrorCode.PreviousOrderStatusUnavailable);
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
            throw new ApplicationValidationException(ApplicationErrorCode.LocationTimestampMustBeUtc, nameof(timestampUtc));
        }

        var nowUtc = timeProvider.GetUtcNow();
        if (timestampUtc > nowUtc.AddMinutes(2) || timestampUtc < nowUtc.AddMinutes(-10))
        {
            throw new ApplicationRangeException(
                ApplicationErrorCode.LocationTimestampOutOfRange,
                nameof(timestampUtc));
        }

        var (driver, restaurantId) = await GetCurrentDriverAsync(cancellationToken);
        var state = await repository.FindOpenDeliveryAsync(
            restaurantId,
            driver.Id,
            cancellationToken)
            ?? throw new ApplicationRuleException(ApplicationErrorCode.LocationOnlyDuringActiveDelivery);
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
            throw new ApplicationAuthorizationException(ApplicationErrorCode.DriverRoleRequired);
        }

        if (string.IsNullOrWhiteSpace(user.UserId) || user.RestaurantId is not Guid restaurantId)
        {
            throw new ApplicationAuthorizationException(ApplicationErrorCode.DriverRestaurantAssignmentMissing);
        }

        var driver = await repository.FindDriverAsync(user.UserId, restaurantId, cancellationToken)
            ?? throw new ApplicationAuthorizationException(ApplicationErrorCode.UserIsNotRestaurantDriver);
        if (!driver.IsActive)
        {
            throw new ApplicationAuthorizationException(ApplicationErrorCode.DriverAccountInactive);
        }

        return (driver, restaurantId);
    }

    private async Task<DriverDeliveryState> RequireOpenDeliveryAsync(
        Driver driver,
        Guid restaurantId,
        CancellationToken cancellationToken) =>
        await repository.FindOpenDeliveryAsync(restaurantId, driver.Id, cancellationToken)
        ?? throw new ApplicationRuleException(ApplicationErrorCode.NoActiveDelivery);

    private static void ValidateCoordinates(double latitude, double longitude)
    {
        if (!double.IsFinite(latitude) || latitude is < -90 or > 90)
        {
            throw new ApplicationRangeException(ApplicationErrorCode.LatitudeOutOfRange, nameof(latitude));
        }

        if (!double.IsFinite(longitude) || longitude is < -180 or > 180)
        {
            throw new ApplicationRangeException(ApplicationErrorCode.LongitudeOutOfRange, nameof(longitude));
        }
    }

}
