using DriverTime.Application;
using Microsoft.Extensions.Hosting;

namespace DriverTime.Web;

public sealed class DeliveryEtaWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<DeliveryEtaWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await DatabaseRetry.ExecuteAsync(
                    async cancellationToken =>
                    {
                        await using var scope = scopeFactory.CreateAsyncScope();
                        var processor = scope.ServiceProvider.GetRequiredService<DeliveryEtaProcessor>();
                        await processor.ProcessAsync(cancellationToken);
                    },
                    logger,
                    "Delivery ETA run",
                    stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError("Delivery ETA run failed ({FailureCategory}).", exception.GetType().Name);
            }
        }
    }
}
