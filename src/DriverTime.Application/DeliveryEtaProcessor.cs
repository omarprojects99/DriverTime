namespace DriverTime.Application;

public sealed class DeliveryEtaProcessor(
    IDeliveryEtaRepository repository,
    IEtaService etaService,
    ILocationBroadcaster broadcaster,
    TimeProvider timeProvider)
{
    public async Task ProcessAsync(CancellationToken cancellationToken = default)
    {
        var deliveries = await repository.GetOpenDeliveriesAsync(cancellationToken);
        foreach (var delivery in deliveries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var nowUtc = timeProvider.GetUtcNow();
            if (!etaService.IsRecalculationDue(delivery.EtaLastCalculatedAtUtc, nowUtc))
            {
                continue;
            }

            if (!await repository.TryClaimEtaRecalculationAsync(
                    delivery.DeliveryId,
                    nowUtc,
                    nowUtc.AddSeconds(-45),
                    cancellationToken))
            {
                continue;
            }

            var result = await etaService.CalculateAsync(delivery, cancellationToken);
            await repository.SaveEtaAsync(delivery.DeliveryId, result, cancellationToken);
            await broadcaster.Publish(
                delivery.RestaurantId,
                new DriverLocationUpdateDto(
                    delivery.DriverId,
                    delivery.DriverName,
                    delivery.DeliveryId,
                    delivery.DriverLocation?.Latitude,
                    delivery.DriverLocation?.Longitude,
                    delivery.LatestLocationAtUtc,
                    delivery.OrderLocation?.Latitude,
                    delivery.OrderLocation?.Longitude,
                    delivery.DriverStatus,
                    delivery.OrderAddress,
                    delivery.DeliveryStatus,
                    result.EstimatedArrivalAtUtc,
                    result.EstimatedReturnAtUtc,
                    result.IsEstimateApproximate,
                    result.CalculatedAtUtc));

            await PublishAlertIfDueAsync(delivery, result, cancellationToken);
        }
    }

    private async Task PublishAlertIfDueAsync(
        DeliveryEtaWorkItem delivery,
        DeliveryEtaResult result,
        CancellationToken cancellationToken)
    {
        if (result.EstimatedReturnAtUtc is not DateTimeOffset estimatedReturnAtUtc ||
            delivery.NextOrderAlertSentAtUtc is not null ||
            timeProvider.GetUtcNow() < estimatedReturnAtUtc.AddMinutes(-delivery.NextOrderPrepMinutes))
        {
            return;
        }

        var sentAtUtc = timeProvider.GetUtcNow();
        if (!await repository.TryMarkNextOrderAlertSentAsync(
                delivery.DeliveryId,
                sentAtUtc,
                cancellationToken))
        {
            return;
        }

        var minutes = Math.Max(0, (int)Math.Ceiling((estimatedReturnAtUtc - sentAtUtc).TotalMinutes));
        var message = $"Driver {delivery.DriverName} is back in about {minutes} min. Start preparing the next order.";
        await broadcaster.PublishAlert(
            delivery.RestaurantId,
            new DeliveryEtaAlert(delivery.RestaurantId, delivery.DeliveryId, message));
    }
}
