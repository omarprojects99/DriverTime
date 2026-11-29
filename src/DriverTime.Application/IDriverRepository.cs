using DriverTime.Domain;

namespace DriverTime.Application;

public interface IDriverRepository
{
    Task<Driver?> FindDriverAsync(
        string userId,
        Guid restaurantId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<DriverOrderDto>> GetAssignedOrdersAsync(
        Guid restaurantId,
        Guid driverId,
        CancellationToken cancellationToken);

    Task<Order?> FindAssignedOrderAsync(
        Guid restaurantId,
        Guid driverId,
        Guid orderId,
        CancellationToken cancellationToken);

    Task<DriverDeliveryState?> FindOpenDeliveryAsync(
        Guid restaurantId,
        Guid driverId,
        CancellationToken cancellationToken);

    Task AddDeliveryAsync(
        Delivery delivery,
        DeliveryOrder deliveryOrder,
        CancellationToken cancellationToken);

    Task AddLocationPointAsync(
        LocationPoint locationPoint,
        CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
