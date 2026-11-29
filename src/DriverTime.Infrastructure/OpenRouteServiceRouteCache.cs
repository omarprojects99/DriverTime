using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using DriverTime.Application;

namespace DriverTime.Infrastructure;

public sealed class OpenRouteServiceRouteCache
{
    private readonly ConcurrentDictionary<string, (DateTimeOffset ExpiresAtUtc, RouteResult Result)> entries = new();

    public bool TryGet(
        string key,
        DateTimeOffset nowUtc,
        [NotNullWhen(true)] out RouteResult? result)
    {
        if (entries.TryGetValue(key, out var cached))
        {
            if (cached.ExpiresAtUtc > nowUtc)
            {
                result = cached.Result;
                return true;
            }

            entries.TryRemove(key, out _);
        }

        result = null;
        return false;
    }

    public void Set(string key, DateTimeOffset expiresAtUtc, RouteResult result) =>
        entries[key] = (expiresAtUtc, result);
}
