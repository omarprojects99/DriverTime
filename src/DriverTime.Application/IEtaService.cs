namespace DriverTime.Application;

public interface IEtaService
{
    Task<DeliveryEtaResult> CalculateAsync(
        DeliveryEtaWorkItem delivery,
        CancellationToken cancellationToken = default);

    bool IsRecalculationDue(DateTimeOffset? lastCalculatedAtUtc, DateTimeOffset nowUtc);
}
