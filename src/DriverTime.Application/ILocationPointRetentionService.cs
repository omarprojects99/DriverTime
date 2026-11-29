namespace DriverTime.Application;

public interface ILocationPointRetentionService
{
    Task<int> DeleteExpiredAsync(
        int retentionDays,
        CancellationToken cancellationToken = default);
}
