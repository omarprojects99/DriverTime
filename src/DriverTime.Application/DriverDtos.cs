using DriverTime.Domain;

namespace DriverTime.Application;

public sealed record DriverOrderDto(
    Guid Id,
    string Address,
    string? Notes,
    OrderStatus Status);

public sealed record DriverCurrentDeliveryDto(
    Guid DeliveryId,
    Guid OrderId,
    string Address,
    string? Notes,
    DeliveryStatus Status,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? DeliveredAtUtc);

public sealed record DriverDashboardDto(
    IReadOnlyList<DriverOrderDto> AssignedOrders,
    DriverCurrentDeliveryDto? CurrentDelivery);

public sealed record DriverDeliveryState(
    Delivery Delivery,
    DeliveryOrder DeliveryOrder,
    Order Order);
