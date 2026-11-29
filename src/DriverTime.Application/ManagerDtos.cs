using DriverTime.Domain;

namespace DriverTime.Application;

public sealed record ManagerDriverDto(
    Guid Id,
    string Name,
    string Email,
    DriverStatus Status,
    bool IsActive);

public sealed record ActiveDriverOption(Guid Id, string Name);

public sealed record ManagerOrderDto(
    Guid Id,
    string Address,
    double? Latitude,
    double? Longitude,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ReadyAtUtc,
    OrderStatus Status,
    Guid? AssignedDriverId,
    string? AssignedDriverName,
    bool LocationFound = false);

public sealed record RestaurantSettingsDto(
    string Name,
    double Latitude,
    double Longitude,
    int NextOrderPrepMinutes);

public sealed record CreateDriverRequest(string Name, string Email, string InitialPassword);

public sealed record CreateOrderRequest(
    string Address,
    string? Notes,
    double? Latitude,
    double? Longitude,
    Guid? AssignedDriverId);

public sealed record UpdateOrderRequest(
    string Address,
    string? Notes,
    double? Latitude,
    double? Longitude);

public sealed record UpdateRestaurantSettingsRequest(
    string Name,
    double Latitude,
    double Longitude,
    int NextOrderPrepMinutes);

public sealed record OrderLocationResult(
    Guid OrderId,
    bool LocationFound,
    OpenRouteServiceFailureCategory? FailureCategory = null);
