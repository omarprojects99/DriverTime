using DriverTime.Application;
using DriverTime.Domain;
using Microsoft.EntityFrameworkCore;

namespace DriverTime.Infrastructure;

public sealed class ManagerDashboardRepository(AppDbContext dbContext) : IManagerDashboardRepository
{
    public async Task<ManagerDashboardRepositorySnapshot?> GetLiveSnapshotAsync(
        Guid restaurantId,
        CancellationToken cancellationToken)
    {
        var restaurant = await dbContext.Restaurants
            .AsNoTracking()
            .Where(item => item.Id == restaurantId)
            .Select(item => new ManagerRestaurantDto(
                item.Id,
                item.Name,
                item.Latitude,
                item.Longitude))
            .FirstOrDefaultAsync(cancellationToken);
        if (restaurant is null)
        {
            return null;
        }

        var openDrivers = await (
                from delivery in dbContext.Deliveries.AsNoTracking()
                join driver in dbContext.Drivers.AsNoTracking()
                    on delivery.DriverId equals driver.Id
                join deliveryOrder in dbContext.DeliveryOrders.AsNoTracking()
                    on delivery.Id equals deliveryOrder.DeliveryId
                join order in dbContext.Orders.AsNoTracking()
                    on deliveryOrder.OrderId equals order.Id
                where driver.RestaurantId == restaurantId &&
                      order.RestaurantId == restaurantId &&
                      order.AssignedDriverId == driver.Id &&
                      (delivery.Status == DeliveryStatus.Active ||
                       delivery.Status == DeliveryStatus.Delivered)
                select new ManagerDriverLiveRecord(
                    driver.Id,
                    delivery.Id,
                    driver.Name,
                    driver.Status,
                    order.Address,
                    order.Latitude,
                    order.Longitude,
                    null,
                    null,
                    null,
                    delivery.EstimatedArrivalAtUtc,
                    delivery.EstimatedReturnAtUtc,
                    delivery.IsEstimateApproximate,
                    delivery.EtaLastCalculatedAtUtc))
            .ToListAsync(cancellationToken);
        if (openDrivers.Count == 0)
        {
            return new ManagerDashboardRepositorySnapshot(restaurant, openDrivers);
        }

        var deliveryIds = openDrivers.Select(driver => driver.DeliveryId).ToArray();
        var latestPoints = await dbContext.LocationPoints
            .AsNoTracking()
            .Where(point => deliveryIds.Contains(point.DeliveryId))
            .OrderByDescending(point => point.TimestampUtc)
            .Select(point => new
            {
                point.DeliveryId,
                point.Latitude,
                point.Longitude,
                point.TimestampUtc
            })
            .ToListAsync(cancellationToken);

        var latestByDelivery = latestPoints
            .GroupBy(point => point.DeliveryId)
            .ToDictionary(group => group.Key, group => group.First());
        var drivers = openDrivers
            .Select(driver =>
            {
                if (!latestByDelivery.TryGetValue(driver.DeliveryId, out var point))
                {
                    return driver;
                }

                return driver with
                {
                    Latitude = point.Latitude,
                    Longitude = point.Longitude,
                    TimestampUtc = point.TimestampUtc
                };
            })
            .ToArray();

        return new ManagerDashboardRepositorySnapshot(restaurant, drivers);
    }
}
