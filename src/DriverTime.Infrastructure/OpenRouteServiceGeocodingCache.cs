using System.Collections.Concurrent;
using DriverTime.Application;

namespace DriverTime.Infrastructure;

public sealed class OpenRouteServiceGeocodingCache(TimeProvider timeProvider)
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(1);
    private readonly ConcurrentDictionary<string, (DateTimeOffset ExpiresAtUtc, IReadOnlyList<AddressSuggestion> Results)> entries = new();

    public bool TryGet(string key, out IReadOnlyList<AddressSuggestion> results)
    {
        if (entries.TryGetValue(key, out var cached))
        {
            if (cached.ExpiresAtUtc > timeProvider.GetUtcNow())
            {
                results = cached.Results;
                return true;
            }

            entries.TryRemove(key, out _);
        }

        results = [];
        return false;
    }

    public void Set(string key, IReadOnlyList<AddressSuggestion> results) =>
        entries[key] = (timeProvider.GetUtcNow() + CacheTtl, results);

    public static string CreateKey(
        string endpoint,
        string address,
        string countryCode,
        GeoCoordinate? focus)
    {
        var normalizedAddress = address.Trim().ToUpperInvariant();
        var normalizedCountry = countryCode.Trim().ToUpperInvariant();
        var focusKey = focus is null
            ? string.Empty
            : $"{Math.Round(focus.Latitude, 3).ToString("F3", System.Globalization.CultureInfo.InvariantCulture)}," +
              $"{Math.Round(focus.Longitude, 3).ToString("F3", System.Globalization.CultureInfo.InvariantCulture)}";
        return $"{endpoint}:{normalizedCountry}:{focusKey}:{normalizedAddress}";
    }
}
