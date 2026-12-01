using DriverTime.Domain;

namespace DriverTime.Application;

public sealed class ManagerDashboardService(
    ICurrentUser currentUser,
    IManagerDashboardRepository repository,
    TimeProvider timeProvider) : IManagerDashboardService
{
    private static readonly TimeSpan NoSignalAfter = TimeSpan.FromSeconds(60);

    public async Task<ManagerDashboardSnapshotDto> GetLiveSnapshotAsync(
        CancellationToken cancellationToken = default)
    {
        var user = await currentUser.GetCurrentUserAsync();
        if (!string.Equals(user.Role, AppRoles.Manager, StringComparison.Ordinal))
        {
            throw new ApplicationAuthorizationException(ApplicationErrorCode.ManagerRoleRequired);
        }

        var restaurantId = user.RestaurantId
            ?? throw new ApplicationAuthorizationException(ApplicationErrorCode.ManagerRestaurantAssignmentMissing);
        var snapshot = await repository.GetLiveSnapshotAsync(restaurantId, cancellationToken)
            ?? throw new ApplicationNotFoundException(ApplicationErrorCode.ManagerRestaurantNotFound);
        var nowUtc = timeProvider.GetUtcNow();
        var drivers = snapshot.Drivers
            .Select(driver => new ManagerLiveDriverDto(
                driver.DriverId,
                driver.DeliveryId,
                driver.DriverName,
                driver.Status,
                driver.OrderAddress,
                driver.OrderLatitude,
                driver.OrderLongitude,
                driver.Latitude,
                driver.Longitude,
                driver.TimestampUtc,
                GetSignalState(driver.TimestampUtc, nowUtc),
                driver.EstimatedArrivalAtUtc,
                driver.EstimatedReturnAtUtc,
                driver.IsEstimateApproximate,
                driver.EtaUpdatedAtUtc))
            .ToArray();

        return new ManagerDashboardSnapshotDto(restaurantId, snapshot.Restaurant, drivers);
    }

    public static DriverSignalState GetSignalState(
        DateTimeOffset? latestTimestampUtc,
        DateTimeOffset nowUtc) =>
        latestTimestampUtc is not DateTimeOffset timestampUtc ||
        nowUtc - timestampUtc >= NoSignalAfter
            ? DriverSignalState.NoSignal
            : DriverSignalState.Live;
}
