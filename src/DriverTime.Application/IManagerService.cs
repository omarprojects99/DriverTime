using DriverTime.Domain;

namespace DriverTime.Application;

public interface IManagerService
{
    Task<IReadOnlyList<ManagerDriverDto>> GetDriversAsync(CancellationToken cancellationToken = default);

    Task<ManagerDriverDto> CreateDriverAsync(
        CreateDriverRequest request,
        CancellationToken cancellationToken = default);

    Task UpdateDriverNameAsync(
        Guid driverId,
        string name,
        CancellationToken cancellationToken = default);

    Task SetDriverActiveAsync(
        Guid driverId,
        bool isActive,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ManagerOrderDto>> GetTodayOrdersAsync(
        OrderStatus? status = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ActiveDriverOption>> GetActiveDriversAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AddressSuggestion>> GetAddressSuggestionsAsync(
        string address,
        CancellationToken cancellationToken = default);

    Task<OrderLocationResult> CreateOrderAsync(
        CreateOrderRequest request,
        CancellationToken cancellationToken = default);

    Task<OrderLocationResult> UpdateOrderAsync(
        Guid orderId,
        UpdateOrderRequest request,
        CancellationToken cancellationToken = default);

    Task AssignOrderDriverAsync(
        Guid orderId,
        Guid? driverId,
        CancellationToken cancellationToken = default);

    Task CancelOrderAsync(Guid orderId, CancellationToken cancellationToken = default);

    Task<RestaurantSettingsDto> GetRestaurantSettingsAsync(CancellationToken cancellationToken = default);

    Task UpdateRestaurantSettingsAsync(
        UpdateRestaurantSettingsRequest request,
        CancellationToken cancellationToken = default);
}
