using DriverTime.Domain;

namespace DriverTime.Application;

public enum DriverSignalState
{
    Live,
    NoSignal
}

public sealed record ManagerRestaurantDto(
    Guid Id,
    string Name,
    double Latitude,
    double Longitude);

public sealed record ManagerLiveDriverDto(
    Guid DriverId,
    Guid DeliveryId,
    string DriverName,
    DriverStatus Status,
    string OrderAddress,
    double? OrderLatitude,
    double? OrderLongitude,
    double? Latitude,
    double? Longitude,
    DateTimeOffset? TimestampUtc,
    DriverSignalState SignalState,
    DateTimeOffset? EstimatedArrivalAtUtc = null,
    DateTimeOffset? EstimatedReturnAtUtc = null,
    bool IsEstimateApproximate = false,
    DateTimeOffset? EtaUpdatedAtUtc = null);

public sealed record ManagerDashboardSnapshotDto(
    Guid RestaurantId,
    ManagerRestaurantDto Restaurant,
    IReadOnlyList<ManagerLiveDriverDto> Drivers);

public sealed record ManagerDriverLiveRecord(
    Guid DriverId,
    Guid DeliveryId,
    string DriverName,
    DriverStatus Status,
    string OrderAddress,
    double? OrderLatitude,
    double? OrderLongitude,
    double? Latitude,
    double? Longitude,
    DateTimeOffset? TimestampUtc,
    DateTimeOffset? EstimatedArrivalAtUtc = null,
    DateTimeOffset? EstimatedReturnAtUtc = null,
    bool IsEstimateApproximate = false,
    DateTimeOffset? EtaUpdatedAtUtc = null);

public sealed record ManagerDashboardRepositorySnapshot(
    ManagerRestaurantDto Restaurant,
    IReadOnlyList<ManagerDriverLiveRecord> Drivers);
