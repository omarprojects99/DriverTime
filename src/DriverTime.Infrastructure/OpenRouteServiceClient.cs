using System.Net.Http.Json;
using System.Text.Json;
using DriverTime.Application;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DriverTime.Infrastructure;

public sealed class OpenRouteServiceClient(
    HttpClient httpClient,
    IConfiguration configuration,
    IOpenRouteServiceRequestGate requestGate,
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

    public async Task<GeocodingResult> GeocodeAsync(
        string address,
        string countryCode,
        GeoCoordinate? focus,
        CancellationToken cancellationToken = default)
    {
        var result = await GetSuggestionsAsync(address, countryCode, focus, cancellationToken);
        var first = result.Suggestions.FirstOrDefault();
        return first is null
            ? new GeocodingResult(null, result.FailureCategory ?? GeocodingFailureCategory.NotFound)
            : new GeocodingResult(new GeoCoordinate(first.Latitude, first.Longitude), null);
    }

    public async Task<AddressSuggestionsResult> GetSuggestionsAsync(
        string address,
        string countryCode,
        GeoCoordinate? focus,
        CancellationToken cancellationToken = default)
    {
        address = address.Trim();
        countryCode = countryCode.Trim().ToUpperInvariant();
        if (address.Length < 3)
        {
            return new AddressSuggestionsResult([], null);
        }

        var cacheKey = OpenRouteServiceGeocodingCache.CreateKey(address, countryCode, focus);
        if (geocodingCache.TryGet(cacheKey, out var cached))
        {
            return cached.Count == 0
                ? new AddressSuggestionsResult(cached, GeocodingFailureCategory.NotFound)
                : new AddressSuggestionsResult(cached, null);
        }

        var key = GetApiKey();
        if (key is null)
        {
            LogUnavailable("missing-key");
            return FailedGeocoding(GeocodingFailureCategory.KeyMissing);
        }

        if (!await requestGate.TryAcquireAsync(OpenRouteServiceEndpoint.Geocoding, cancellationToken))
        {
            LogUnavailable("rate-limit");
            return FailedGeocoding(GeocodingFailureCategory.RateLimited);
        }

        var query = BuildGeocodingQuery(address, countryCode, focus, 5);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, query);
            if (!request.Headers.TryAddWithoutValidation("Authorization", key))
            {
                LogUnavailable("invalid-authorization-header");
                return FailedGeocoding(GeocodingFailureCategory.InvalidResponse);
            }

            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var failure = GetFailureCategory(response.StatusCode);
                LogUnavailable(LogCategory(failure));
                return FailedGeocoding(failure);
            }

            using var payload = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
            var features = payload.RootElement.GetProperty("features");
            var results = new List<AddressSuggestion>();
            foreach (var feature in features.EnumerateArray())
            {
                var coordinates = feature.GetProperty("geometry").GetProperty("coordinates");
                var longitude = coordinates[0].GetDouble();
                var latitude = coordinates[1].GetDouble();
                var label = feature.GetProperty("properties").GetProperty("label").GetString();
                if (!double.IsFinite(latitude) || latitude is < -90 or > 90 ||
                    !double.IsFinite(longitude) || longitude is < -180 or > 180 ||
                    string.IsNullOrWhiteSpace(label))
                {
                    throw new JsonException("Geocoding response contains an invalid feature.");
                }

                results.Add(new AddressSuggestion(label, latitude, longitude));
                if (results.Count == 5)
                {
                    break;
                }
            }

            var suggestions = results.ToArray();
            geocodingCache.Set(cacheKey, suggestions);
            return suggestions.Length == 0
                ? new AddressSuggestionsResult(suggestions, GeocodingFailureCategory.NotFound)
                : new AddressSuggestionsResult(suggestions, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            LogUnavailable("timeout");
            return FailedGeocoding(GeocodingFailureCategory.Unavailable);
        }
        catch (HttpRequestException)
        {
            LogUnavailable("network");
            return FailedGeocoding(GeocodingFailureCategory.Unavailable);
        }
        catch (IOException)
        {
            LogUnavailable("network");
            return FailedGeocoding(GeocodingFailureCategory.Unavailable);
        }
        catch (JsonException)
        {
            LogUnavailable("invalid-response");
            return FailedGeocoding(GeocodingFailureCategory.InvalidResponse);
        }
        catch (KeyNotFoundException)
        {
            LogUnavailable("invalid-response");
            return FailedGeocoding(GeocodingFailureCategory.InvalidResponse);
        }
        catch (IndexOutOfRangeException)
        {
            LogUnavailable("invalid-response");
            return FailedGeocoding(GeocodingFailureCategory.InvalidResponse);
        }
        catch (InvalidOperationException)
        {
            LogUnavailable("invalid-response");
            return FailedGeocoding(GeocodingFailureCategory.InvalidResponse);
        }
        catch (FormatException)
        {
            LogUnavailable("invalid-response");
            return FailedGeocoding(GeocodingFailureCategory.InvalidResponse);
        }
    }

    private static AddressSuggestionsResult FailedGeocoding(GeocodingFailureCategory category) =>
        new([], category);

    private static GeocodingFailureCategory GetFailureCategory(System.Net.HttpStatusCode statusCode) =>
        statusCode switch
        {
            System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden =>
                GeocodingFailureCategory.KeyRejected,
            System.Net.HttpStatusCode.TooManyRequests => GeocodingFailureCategory.RateLimited,
            >= System.Net.HttpStatusCode.InternalServerError => GeocodingFailureCategory.Unavailable,
            _ => GeocodingFailureCategory.InvalidResponse
        };

    private static string LogCategory(GeocodingFailureCategory category) =>
        category switch
        {
            GeocodingFailureCategory.KeyRejected => "key-rejected",
            GeocodingFailureCategory.RateLimited => "rate-limit",
            GeocodingFailureCategory.Unavailable => "unavailable",
            _ => "invalid-response"
        };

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
