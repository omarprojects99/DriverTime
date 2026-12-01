using DriverTime.Domain;

namespace DriverTime.Application;

public sealed record DeliveryEtaWorkItem(
    Guid RestaurantId,
    Guid DeliveryId,
    Guid DriverId,
    string DriverName,
    DriverStatus DriverStatus,
    DeliveryStatus DeliveryStatus,
    string OrderAddress,
    GeoCoordinate? OrderLocation,
    GeoCoordinate RestaurantLocation,
    GeoCoordinate? DriverLocation,
    DateTimeOffset? LatestLocationAtUtc,
    DateTimeOffset? EtaLastCalculatedAtUtc,
    DateTimeOffset? EstimatedArrivalAtUtc,
    DateTimeOffset? EstimatedReturnAtUtc,
    DateTimeOffset? NextOrderAlertSentAtUtc,
    int NextOrderPrepMinutes);

public sealed record DeliveryEtaResult(
    DateTimeOffset? EstimatedArrivalAtUtc,
    DateTimeOffset? EstimatedReturnAtUtc,
    bool IsEstimateApproximate,
    DateTimeOffset CalculatedAtUtc);

public sealed record DeliveryEtaAlert(
    Guid RestaurantId,
    Guid DeliveryId,
    string DriverName,
    int MinutesUntilReturn);
