using DriverTime.Domain;

namespace DriverTime.Application;

public interface IManagerRepository
{
    Task<IReadOnlyList<ManagerDriverDto>> GetDriversAsync(
        Guid restaurantId,
        CancellationToken cancellationToken);

    Task<ManagerDriverDto> CreateDriverAsync(
        Guid restaurantId,
        string name,
        string email,
        string initialPassword,
        CancellationToken cancellationToken);

    Task<bool> UpdateDriverNameAsync(
        Guid restaurantId,
        Guid driverId,
        string name,
        CancellationToken cancellationToken);

    Task<bool> SetDriverActiveAsync(
        Guid restaurantId,
        Guid driverId,
        bool isActive,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ManagerOrderDto>> GetOrdersAsync(
        Guid restaurantId,
        DateTimeOffset startUtc,
        DateTimeOffset endUtc,
        OrderStatus? status,
        CancellationToken cancellationToken);

    Task<Order?> FindOrderAsync(
        Guid restaurantId,
        Guid orderId,
        CancellationToken cancellationToken);

    Task<ActiveDriverOption?> FindActiveDriverAsync(
        Guid restaurantId,
        Guid driverId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ActiveDriverOption>> GetActiveDriversAsync(
        Guid restaurantId,
        CancellationToken cancellationToken);

    Task AddOrderAsync(Order order, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    Task<Restaurant?> FindRestaurantAsync(
        Guid restaurantId,
        CancellationToken cancellationToken);
}
