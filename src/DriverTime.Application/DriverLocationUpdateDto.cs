using DriverTime.Domain;

namespace DriverTime.Application;

public sealed record DriverLocationUpdateDto(
    Guid DriverId,
    string DriverName,
    Guid DeliveryId,
    double? Latitude,
    double? Longitude,
    DateTimeOffset? TimestampUtc,
    double? OrderLatitude,
    double? OrderLongitude,
    DriverStatus DriverStatus,
    string OrderAddress,
    DeliveryStatus DeliveryStatus,
    DateTimeOffset? EstimatedArrivalAtUtc = null,
    DateTimeOffset? EstimatedReturnAtUtc = null,
    bool IsEstimateApproximate = false,
    DateTimeOffset? EtaUpdatedAtUtc = null);
