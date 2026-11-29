namespace DriverTime.Application;

public interface IDriverService
{
    Task<DriverDashboardDto> GetDashboardAsync(CancellationToken cancellationToken = default);

    Task StartDeliveryAsync(Guid orderId, CancellationToken cancellationToken = default);

    Task MarkDeliveredAsync(CancellationToken cancellationToken = default);

    Task MarkReturnedAsync(CancellationToken cancellationToken = default);

    Task CancelDeliveryAsync(CancellationToken cancellationToken = default);

    Task RecordLocationAsync(
        double latitude,
        double longitude,
        DateTimeOffset timestampUtc,
        CancellationToken cancellationToken = default);
}
