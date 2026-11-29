using System.Net.Http.Json;
using System.Text.Json;
using DriverTime.Application;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DriverTime.Infrastructure;

public sealed class OpenRouteServiceClient(
    HttpClient httpClient,
    IConfiguration configuration,
    OpenRouteServiceRequestGate requestGate,
    OpenRouteServiceRouteCache routeCache,
    OpenRouteServiceGeocodingCache geocodingCache,
    TimeProvider timeProvider,
    ILogger<OpenRouteServiceClient> logger) : IRouteService, IGeocodingService
{
    private static readonly TimeSpan RouteCacheTtl = TimeSpan.FromMinutes(2);
    private readonly string? apiKey = configuration["OpenRouteService:ApiKey"];

    public async Task<RouteResult> GetRouteAsync(
        GeoCoordinate from,
        GeoCoordinate to,
        CancellationToken cancellationToken = default)
    {
        var cacheKey = $"{CoordinateKey(from)}:{CoordinateKey(to)}";
        if (routeCache.TryGet(cacheKey, timeProvider.GetUtcNow(), out var cached))
        {
            return cached;
        }

        var key = GetApiKey();
        if (key is null)
        {
            LogUnavailable("missing-key");
            return ApproximateAndCache(cacheKey, from, to);
        }

        if (!await requestGate.TryAcquireAsync(OpenRouteServiceEndpoint.Directions, cancellationToken))
        {
            LogUnavailable("rate-limit");
            return ApproximateAndCache(cacheKey, from, to);
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "v2/directions/driving-car");
            if (!request.Headers.TryAddWithoutValidation("Authorization", key))
            {
                LogUnavailable("invalid-authorization-header");
                return ApproximateAndCache(cacheKey, from, to);
            }

            request.Content = JsonContent.Create(new
            {
                coordinates = new[]
                {
                    new[] { from.Longitude, from.Latitude },
                    new[] { to.Longitude, to.Latitude }
                }
            });
            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                LogUnavailable(response.StatusCode == System.Net.HttpStatusCode.TooManyRequests
                    ? "quota"
                    : $"http-{(int)response.StatusCode}");
                return ApproximateAndCache(cacheKey, from, to);
            }

            using var payload = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
            var summary = payload.RootElement
                .GetProperty("routes")[0]
                .GetProperty("summary");
            var result = new RouteResult(
                summary.GetProperty("duration").GetDouble(),
                summary.GetProperty("distance").GetDouble(),
                false);
            routeCache.Set(cacheKey, timeProvider.GetUtcNow() + RouteCacheTtl, result);
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            LogUnavailable("timeout");
            return ApproximateAndCache(cacheKey, from, to);
        }
        catch (HttpRequestException)
        {
            LogUnavailable("network");
            return ApproximateAndCache(cacheKey, from, to);
        }
        catch (IOException)
        {
            LogUnavailable("network");
            return ApproximateAndCache(cacheKey, from, to);
        }
        catch (JsonException)
        {
            LogUnavailable("invalid-response");
            return ApproximateAndCache(cacheKey, from, to);
        }
        catch (KeyNotFoundException)
        {
            LogUnavailable("invalid-response");
            return ApproximateAndCache(cacheKey, from, to);
        }
        catch (InvalidOperationException)
        {
            LogUnavailable("invalid-response");
            return ApproximateAndCache(cacheKey, from, to);
        }
        catch (FormatException)
        {
            LogUnavailable("invalid-response");
            return ApproximateAndCache(cacheKey, from, to);
        }
        catch (IndexOutOfRangeException)
        {
            LogUnavailable("invalid-response");
            return ApproximateAndCache(cacheKey, from, to);
        }
    }

    public async Task<GeoCoordinate?> GeocodeAsync(
        string address,
        string countryCode,
        GeoCoordinate? focus,
        CancellationToken cancellationToken = default)
    {
        var first = (await GetSuggestionsAsync(address, countryCode, focus, cancellationToken))
            .FirstOrDefault();
        return first is null ? null : new GeoCoordinate(first.Latitude, first.Longitude);
    }

    public async Task<IReadOnlyList<AddressSuggestion>> GetSuggestionsAsync(
        string address,
        string countryCode,
        GeoCoordinate? focus,
        CancellationToken cancellationToken = default)
    {
        address = address.Trim();
        countryCode = countryCode.Trim().ToUpperInvariant();
        if (address.Length < 3)
        {
            return [];
        }

        var cacheKey = OpenRouteServiceGeocodingCache.CreateKey(address, countryCode, focus);
        if (geocodingCache.TryGet(cacheKey, out var cached))
        {
            return cached;
        }

        var key = GetApiKey();
        if (key is null)
        {
            LogUnavailable("missing-key");
            return [];
        }

        if (!await requestGate.TryAcquireAsync(OpenRouteServiceEndpoint.Geocoding, cancellationToken))
        {
            LogUnavailable("rate-limit");
            return [];
        }

        var query = BuildGeocodingQuery(address, countryCode, focus, 5);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, query);
            if (!request.Headers.TryAddWithoutValidation("Authorization", key))
            {
                LogUnavailable("invalid-authorization-header");
                return [];
            }

            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                LogUnavailable(response.StatusCode == System.Net.HttpStatusCode.TooManyRequests
                    ? "quota"
                    : $"http-{(int)response.StatusCode}");
                return [];
            }

            using var payload = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
            var features = payload.RootElement.GetProperty("features");
            var results = features.EnumerateArray()
                .Select(feature =>
                {
                    var coordinates = feature.GetProperty("geometry").GetProperty("coordinates");
                    var longitude = coordinates[0].GetDouble();
                    var latitude = coordinates[1].GetDouble();
                    var label = feature.GetProperty("properties").GetProperty("label").GetString();
                    return double.IsFinite(latitude) && latitude is >= -90 and <= 90 &&
                           double.IsFinite(longitude) && longitude is >= -180 and <= 180 &&
                           !string.IsNullOrWhiteSpace(label)
                        ? new AddressSuggestion(label, latitude, longitude)
                        : null;
                })
                .Where(suggestion => suggestion is not null)
                .Take(5)
                .Select(suggestion => suggestion!)
                .ToArray();
            geocodingCache.Set(cacheKey, results);
            return results;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            LogUnavailable("timeout");
            return [];
        }
        catch (HttpRequestException)
        {
            LogUnavailable("network");
            return [];
        }
        catch (IOException)
        {
            LogUnavailable("network");
            return [];
        }
        catch (JsonException)
        {
            LogUnavailable("invalid-response");
            return [];
        }
        catch (KeyNotFoundException)
        {
            LogUnavailable("invalid-response");
            return [];
        }
        catch (IndexOutOfRangeException)
        {
            LogUnavailable("invalid-response");
            return [];
        }
        catch (InvalidOperationException)
        {
            LogUnavailable("invalid-response");
            return [];
        }
        catch (FormatException)
        {
            LogUnavailable("invalid-response");
            return [];
        }
    }

    private static string BuildGeocodingQuery(
        string address,
        string countryCode,
        GeoCoordinate? focus,
        int size)
    {
        var query = $"geocode/search?text={Uri.EscapeDataString(address)}" +
            $"&boundary.country={Uri.EscapeDataString(countryCode)}&size={size}";
        if (focus is not null)
        {
            query += $"&focus.point.lon={focus.Longitude.ToString(System.Globalization.CultureInfo.InvariantCulture)}" +
                $"&focus.point.lat={focus.Latitude.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        }

        return query;
    }

    private string? GetApiKey() =>
        string.IsNullOrWhiteSpace(apiKey) ? null : apiKey;

    private void LogUnavailable(string category) =>
        logger.LogWarning("OpenRouteService request unavailable ({FailureCategory}).", category);

    private RouteResult ApproximateAndCache(string cacheKey, GeoCoordinate from, GeoCoordinate to)
    {
        var fallback = RouteFallback.Calculate(from, to);
        routeCache.Set(cacheKey, timeProvider.GetUtcNow() + RouteCacheTtl, fallback);
        return fallback;
    }

    private static string CoordinateKey(GeoCoordinate coordinate) =>
        $"{Math.Round(coordinate.Latitude, 3).ToString("F3", System.Globalization.CultureInfo.InvariantCulture)}," +
        $"{Math.Round(coordinate.Longitude, 3).ToString("F3", System.Globalization.CultureInfo.InvariantCulture)}";
}
