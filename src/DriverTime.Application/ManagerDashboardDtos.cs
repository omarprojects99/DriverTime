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
    DriverSignalState SignalState);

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
    DateTimeOffset? TimestampUtc);

public sealed record ManagerDashboardRepositorySnapshot(
    ManagerRestaurantDto Restaurant,
    IReadOnlyList<ManagerDriverLiveRecord> Drivers);
