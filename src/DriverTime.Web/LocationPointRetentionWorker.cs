using DriverTime.Application;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DriverTime.Web;

public sealed class LocationPointRetentionWorker(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    TimeProvider timeProvider,
    ILogger<LocationPointRetentionWorker> logger) : BackgroundService
{
    private static readonly TimeSpan RunInterval = TimeSpan.FromDays(1);
    private readonly int _retentionDays = configuration.GetValue<int?>("Retention:LocationPointDays") ?? 30;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_retentionDays < 1)
        {
            throw new InvalidOperationException("Retention:LocationPointDays must be at least one.");
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            await DeleteExpiredPointsAsync(stoppingToken);
            await Task.Delay(RunInterval, timeProvider, stoppingToken);
        }
    }

    private async Task DeleteExpiredPointsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var retentionService = scope.ServiceProvider.GetRequiredService<ILocationPointRetentionService>();
        var deletedCount = await retentionService.DeleteExpiredAsync(_retentionDays, cancellationToken);
        logger.LogInformation(
            "Deleted {LocationPointCount} location points older than {RetentionDays} days.",
            deletedCount,
            _retentionDays);
    }
}
