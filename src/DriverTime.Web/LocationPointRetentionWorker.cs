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
    private static readonly TimeSpan FailureRetryInterval = TimeSpan.FromSeconds(30);
    private readonly int _retentionDays = configuration.GetValue<int?>("Retention:LocationPointDays") ?? 30;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_retentionDays < 1)
        {
            throw new InvalidOperationException("Retention:LocationPointDays must be at least one.");
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var runSucceeded = false;
            try
            {
                await DatabaseRetry.ExecuteAsync(
                    DeleteExpiredPointsAsync,
                    logger,
                    "Location retention run",
                    stoppingToken);
                runSucceeded = true;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(
                    "Location retention run failed ({FailureCategory}).",
                    exception.GetType().Name);
            }

            try
            {
                await Task.Delay(
                    runSucceeded ? RunInterval : FailureRetryInterval,
                    timeProvider,
                    stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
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
