using DriverTime.Application;
using Microsoft.EntityFrameworkCore;

namespace DriverTime.Infrastructure;

public sealed class LocationPointRetentionRepository(AppDbContext dbContext)
    : ILocationPointRetentionRepository
{
    public Task<int> DeleteOlderThanAsync(
        DateTimeOffset cutoffUtc,
        CancellationToken cancellationToken) =>
        dbContext.LocationPoints
            .Where(point => point.TimestampUtc < cutoffUtc)
            .ExecuteDeleteAsync(cancellationToken);
}
