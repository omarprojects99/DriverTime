namespace DriverTime.Application;

public sealed class LocationPointRetentionService(
    ILocationPointRetentionRepository repository,
    TimeProvider timeProvider) : ILocationPointRetentionService
{
    public Task<int> DeleteExpiredAsync(
        int retentionDays,
        CancellationToken cancellationToken = default)
    {
        if (retentionDays <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(retentionDays),
                "Location-point retention must be at least one day.");
        }

        var cutoffUtc = timeProvider.GetUtcNow().AddDays(-retentionDays);
        return repository.DeleteOlderThanAsync(cutoffUtc, cancellationToken);
    }
}
