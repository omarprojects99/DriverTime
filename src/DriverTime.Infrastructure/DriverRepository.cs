using DriverTime.Application;
using DriverTime.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DriverTime.Infrastructure;

public sealed class DriverRepository(AppDbContext dbContext) : IDriverRepository
{
    public Task<Driver?> FindDriverAsync(
        string userId,
        Guid restaurantId,
        CancellationToken cancellationToken) =>
        dbContext.Drivers.FirstOrDefaultAsync(
            driver => driver.UserId == userId && driver.RestaurantId == restaurantId,
            cancellationToken);

    public async Task<IReadOnlyList<DriverOrderDto>> GetAssignedOrdersAsync(
        Guid restaurantId,
        Guid driverId,
        CancellationToken cancellationToken) =>
        await dbContext.Orders
            .AsNoTracking()
            .Where(order =>
                order.RestaurantId == restaurantId &&
                order.AssignedDriverId == driverId &&
                order.Status != OrderStatus.OnDelivery &&
                order.Status != OrderStatus.Delivered &&
                order.Status != OrderStatus.Cancelled)
            .OrderBy(order => order.CreatedAtUtc)
            .Select(order => new DriverOrderDto(
                order.Id,
                order.Address,
                order.Notes,
                order.Status))
            .ToListAsync(cancellationToken);

    public Task<Order?> FindAssignedOrderAsync(
        Guid restaurantId,
        Guid driverId,
        Guid orderId,
        CancellationToken cancellationToken) =>
        dbContext.Orders.FirstOrDefaultAsync(
            order =>
                order.RestaurantId == restaurantId &&
                order.AssignedDriverId == driverId &&
                order.Id == orderId &&
                order.Status != OrderStatus.OnDelivery &&
                order.Status != OrderStatus.Delivered &&
                order.Status != OrderStatus.Cancelled,
            cancellationToken);

    public async Task<DriverDeliveryState?> FindOpenDeliveryAsync(
        Guid restaurantId,
        Guid driverId,
        CancellationToken cancellationToken)
    {
        var delivery = await dbContext.Deliveries
            .Where(item =>
                item.DriverId == driverId &&
                (item.Status == DeliveryStatus.Active || item.Status == DeliveryStatus.Delivered))
            .OrderByDescending(item => item.StartedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
        if (delivery is null)
        {
            return null;
        }

        var deliveryOrder = await dbContext.DeliveryOrders
            .FirstOrDefaultAsync(
                item => item.DeliveryId == delivery.Id,
                cancellationToken)
            ?? throw new InvalidOperationException("The current delivery has no linked order.");
        var order = await dbContext.Orders.FirstOrDefaultAsync(
            item =>
                item.Id == deliveryOrder.OrderId &&
                item.RestaurantId == restaurantId &&
                item.AssignedDriverId == driverId,
            cancellationToken)
            ?? throw new InvalidOperationException("The current delivery order is outside the driver's restaurant.");

        return new DriverDeliveryState(delivery, deliveryOrder, order);
    }

    public async Task AddDeliveryAsync(
        Delivery delivery,
        DeliveryOrder deliveryOrder,
        CancellationToken cancellationToken)
    {
        dbContext.Deliveries.Add(delivery);
        dbContext.DeliveryOrders.Add(deliveryOrder);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            RestoreStartState(delivery, deliveryOrder);
            if (exception.InnerException is PostgresException
                {
                    SqlState: PostgresErrorCodes.UniqueViolation,
                    ConstraintName: "IX_Deliveries_DriverId_Open"
                })
            {
                throw new InvalidOperationException(
                    "Another delivery was started for this driver. Finish or cancel it before starting another.",
                    exception);
            }

            throw;
        }
    }

    public async Task AddLocationPointAsync(
        LocationPoint locationPoint,
        CancellationToken cancellationToken)
    {
        dbContext.LocationPoints.Add(locationPoint);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        dbContext.SaveChangesAsync(cancellationToken);

    private void RestoreStartState(Delivery delivery, DeliveryOrder deliveryOrder)
    {
        dbContext.Entry(delivery).State = EntityState.Detached;
        dbContext.Entry(deliveryOrder).State = EntityState.Detached;

        var trackedDriver = dbContext.Drivers.Local
            .FirstOrDefault(driver => driver.Id == delivery.DriverId);
        if (trackedDriver is not null)
        {
            RestoreTrackedEntity(dbContext.Entry(trackedDriver));
        }

        var trackedOrder = dbContext.Orders.Local
            .FirstOrDefault(order => order.Id == deliveryOrder.OrderId);
        if (trackedOrder is not null)
        {
            RestoreTrackedEntity(dbContext.Entry(trackedOrder));
        }
    }

    private static void RestoreTrackedEntity<T>(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<T> entry)
        where T : class
    {
        entry.CurrentValues.SetValues(entry.OriginalValues);
        entry.State = EntityState.Unchanged;
    }
}
