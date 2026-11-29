namespace DriverTime.Application;

public interface IDeliveryEtaRepository
{
    Task<IReadOnlyList<DeliveryEtaWorkItem>> GetOpenDeliveriesAsync(
        CancellationToken cancellationToken);

    Task SaveEtaAsync(
        Guid deliveryId,
        DeliveryEtaResult result,
        CancellationToken cancellationToken);

    Task<bool> TryClaimEtaRecalculationAsync(
        Guid deliveryId,
        DateTimeOffset startedAtUtc,
        DateTimeOffset dueBeforeUtc,
        CancellationToken cancellationToken);

    Task<bool> TryMarkNextOrderAlertSentAsync(
        Guid deliveryId,
        DateTimeOffset sentAtUtc,
        CancellationToken cancellationToken);
}
