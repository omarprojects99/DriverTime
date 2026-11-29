namespace DriverTime.Infrastructure;

public enum OpenRouteServiceEndpoint
{
    Directions,
    Geocoding
}

public interface IOpenRouteServiceRequestGate
{
    Task<bool> TryAcquireAsync(
        OpenRouteServiceEndpoint endpoint,
        CancellationToken cancellationToken);
}

public sealed class OpenRouteServiceRequestGate(TimeProvider timeProvider) : IOpenRouteServiceRequestGate
{
    private static readonly TimeSpan MinimumRequestSpacing = TimeSpan.FromSeconds(2);
    private static readonly IReadOnlyDictionary<OpenRouteServiceEndpoint, int> DailyLimits =
        new Dictionary<OpenRouteServiceEndpoint, int>
        {
            [OpenRouteServiceEndpoint.Directions] = 1800,
            [OpenRouteServiceEndpoint.Geocoding] = 900
        };

    private readonly SemaphoreSlim semaphore = new(1, 1);
    private readonly Dictionary<(OpenRouteServiceEndpoint Endpoint, DateOnly Day), int> counts = [];
    private DateTimeOffset lastRequestUtc = DateTimeOffset.MinValue;

    public async Task<bool> TryAcquireAsync(
        OpenRouteServiceEndpoint endpoint,
        CancellationToken cancellationToken)
    {
        await semaphore.WaitAsync(cancellationToken);
        try
        {
            var nowUtc = timeProvider.GetUtcNow();
            var date = DateOnly.FromDateTime(nowUtc.UtcDateTime);
            var countKey = (endpoint, date);
            counts.TryGetValue(countKey, out var currentCount);
            if (currentCount >= DailyLimits[endpoint])
            {
                return false;
            }

            var availableAtUtc = lastRequestUtc + MinimumRequestSpacing;
            if (nowUtc < availableAtUtc)
            {
                await Task.Delay(availableAtUtc - nowUtc, timeProvider, cancellationToken);
            }

            nowUtc = timeProvider.GetUtcNow();
            counts[countKey] = currentCount + 1;
            lastRequestUtc = nowUtc;
            foreach (var oldKey in counts.Keys.Where(key => key.Day < date).ToArray())
            {
                counts.Remove(oldKey);
            }

            return true;
        }
        finally
        {
            semaphore.Release();
        }
    }
}
