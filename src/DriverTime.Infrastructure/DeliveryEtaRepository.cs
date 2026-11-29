using DriverTime.Application;
using DriverTime.Domain;
using Microsoft.EntityFrameworkCore;

namespace DriverTime.Infrastructure;

public sealed class DeliveryEtaRepository(AppDbContext dbContext) : IDeliveryEtaRepository
{
    public async Task<IReadOnlyList<DeliveryEtaWorkItem>> GetOpenDeliveriesAsync(
        CancellationToken cancellationToken)
    {
        var records = await (
                from delivery in dbContext.Deliveries.AsNoTracking()
                join driver in dbContext.Drivers.AsNoTracking()
                    on delivery.DriverId equals driver.Id
                join restaurant in dbContext.Restaurants.AsNoTracking()
                    on driver.RestaurantId equals restaurant.Id
                join deliveryOrder in dbContext.DeliveryOrders.AsNoTracking()
                    on delivery.Id equals deliveryOrder.DeliveryId
                join order in dbContext.Orders.AsNoTracking()
                    on deliveryOrder.OrderId equals order.Id
                where order.RestaurantId == restaurant.Id &&
                      order.AssignedDriverId == driver.Id &&
                      (delivery.Status == DeliveryStatus.Active ||
                       delivery.Status == DeliveryStatus.Delivered)
                select new
                {
                    RestaurantId = restaurant.Id,
                    DeliveryId = delivery.Id,
                    DriverId = driver.Id,
                    DriverName = driver.Name,
                    DriverStatus = driver.Status,
                    DeliveryStatus = delivery.Status,
                    OrderAddress = order.Address,
                    OrderLatitude = order.Latitude,
                    OrderLongitude = order.Longitude,
                    RestaurantLatitude = restaurant.Latitude,
                    RestaurantLongitude = restaurant.Longitude,
                    delivery.EtaLastCalculatedAtUtc,
                    delivery.EstimatedArrivalAtUtc,
                    delivery.EstimatedReturnAtUtc,
                    delivery.NextOrderAlertSentAtUtc,
                    restaurant.NextOrderPrepMinutes
                })
            .ToListAsync(cancellationToken);

        if (records.Count == 0)
        {
            return [];
        }

        var deliveryIds = records.Select(record => record.DeliveryId).ToArray();
        var locations = await dbContext.LocationPoints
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
        var latestLocations = locations
            .GroupBy(point => point.DeliveryId)
            .ToDictionary(group => group.Key, group => group.First());

        return records.Select(record =>
        {
            latestLocations.TryGetValue(record.DeliveryId, out var latest);
            return new DeliveryEtaWorkItem(
                record.RestaurantId,
                record.DeliveryId,
                record.DriverId,
                record.DriverName,
                record.DriverStatus,
                record.DeliveryStatus,
                record.OrderAddress,
                record.OrderLatitude is double orderLatitude &&
                record.OrderLongitude is double orderLongitude
                    ? new GeoCoordinate(orderLatitude, orderLongitude)
                    : null,
                new GeoCoordinate(record.RestaurantLatitude, record.RestaurantLongitude),
                latest is null ? null : new GeoCoordinate(latest.Latitude, latest.Longitude),
                latest?.TimestampUtc,
                record.EtaLastCalculatedAtUtc,
                record.EstimatedArrivalAtUtc,
                record.EstimatedReturnAtUtc,
                record.NextOrderAlertSentAtUtc,
                record.NextOrderPrepMinutes);
        }).ToArray();
    }

    public async Task SaveEtaAsync(
        Guid deliveryId,
        DeliveryEtaResult result,
        CancellationToken cancellationToken)
    {
        var delivery = await dbContext.Deliveries.FirstOrDefaultAsync(
            item => item.Id == deliveryId,
            cancellationToken)
            ?? throw new KeyNotFoundException("The delivery was not found while saving its ETA.");

        delivery.EstimatedArrivalAtUtc = result.EstimatedArrivalAtUtc;
        delivery.EstimatedReturnAtUtc = result.EstimatedReturnAtUtc;
        delivery.IsEstimateApproximate = result.IsEstimateApproximate;
        delivery.EtaLastCalculatedAtUtc = result.CalculatedAtUtc;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> TryClaimEtaRecalculationAsync(
        Guid deliveryId,
        DateTimeOffset startedAtUtc,
        DateTimeOffset dueBeforeUtc,
        CancellationToken cancellationToken) =>
        await dbContext.Deliveries
            .Where(delivery =>
                delivery.Id == deliveryId &&
                (delivery.Status == DeliveryStatus.Active ||
                 delivery.Status == DeliveryStatus.Delivered) &&
                (delivery.EtaLastCalculatedAtUtc == null ||
                 delivery.EtaLastCalculatedAtUtc <= dueBeforeUtc) &&
                (delivery.EtaCalculationStartedAtUtc == null ||
                 delivery.EtaCalculationStartedAtUtc <= dueBeforeUtc))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(delivery => delivery.EtaCalculationStartedAtUtc, startedAtUtc),
                cancellationToken) == 1;

    public async Task<bool> TryMarkNextOrderAlertSentAsync(
        Guid deliveryId,
        DateTimeOffset sentAtUtc,
        CancellationToken cancellationToken) =>
        await dbContext.Deliveries
            .Where(delivery =>
                delivery.Id == deliveryId &&
                delivery.NextOrderAlertSentAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(delivery => delivery.NextOrderAlertSentAtUtc, sentAtUtc),
                cancellationToken) == 1;
}
