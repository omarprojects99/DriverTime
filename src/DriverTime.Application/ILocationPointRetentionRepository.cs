namespace DriverTime.Application;

public interface ILocationPointRetentionRepository
{
    Task<int> DeleteOlderThanAsync(
        DateTimeOffset cutoffUtc,
        CancellationToken cancellationToken);
}
