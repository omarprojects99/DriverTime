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

    public static Uri CreateBaseAddress(IConfiguration configuration)
    {
        var baseUrl = configuration["OpenRouteService:BaseUrl"]?.Trim();
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            baseUrl = "https://api.heigit.org";
        }

        return new Uri($"{baseUrl.TrimEnd('/')}/", UriKind.Absolute);
    }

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
            LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.KeyMissing));
            return ApproximateAndCache(
                cacheKey,
                from,
                to,
                OpenRouteServiceFailureCategory.KeyMissing);
        }

        if (!await requestGate.TryAcquireAsync(OpenRouteServiceEndpoint.Directions, cancellationToken))
        {
            LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.RateLimited));
            return ApproximateAndCache(
                cacheKey,
                from,
                to,
                OpenRouteServiceFailureCategory.RateLimited);
        }

        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                "openrouteservice/v2/directions/driving-car");
            if (!request.Headers.TryAddWithoutValidation("Authorization", key))
            {
                LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.InvalidResponse));
                return ApproximateAndCache(
                    cacheKey,
                    from,
                    to,
                    OpenRouteServiceFailureCategory.InvalidResponse);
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
                var failure = GetFailureCategory(response.StatusCode);
                LogUnavailable(LogCategory(failure));
                return ApproximateAndCache(cacheKey, from, to, failure);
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
            LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.Unavailable));
            return ApproximateAndCache(
                cacheKey,
                from,
                to,
                OpenRouteServiceFailureCategory.Unavailable);
        }
        catch (HttpRequestException)
        {
            LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.Unavailable));
            return ApproximateAndCache(
                cacheKey,
                from,
                to,
                OpenRouteServiceFailureCategory.Unavailable);
        }
        catch (IOException)
        {
            LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.Unavailable));
            return ApproximateAndCache(
                cacheKey,
                from,
                to,
                OpenRouteServiceFailureCategory.Unavailable);
        }
        catch (JsonException)
        {
            LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.InvalidResponse));
            return ApproximateAndCache(
                cacheKey,
                from,
                to,
                OpenRouteServiceFailureCategory.InvalidResponse);
        }
        catch (KeyNotFoundException)
        {
            LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.InvalidResponse));
            return ApproximateAndCache(
                cacheKey,
                from,
                to,
                OpenRouteServiceFailureCategory.InvalidResponse);
        }
        catch (InvalidOperationException)
        {
            LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.InvalidResponse));
            return ApproximateAndCache(
                cacheKey,
                from,
                to,
                OpenRouteServiceFailureCategory.InvalidResponse);
        }
        catch (FormatException)
        {
            LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.InvalidResponse));
            return ApproximateAndCache(
                cacheKey,
                from,
                to,
                OpenRouteServiceFailureCategory.InvalidResponse);
        }
        catch (IndexOutOfRangeException)
        {
            LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.InvalidResponse));
            return ApproximateAndCache(
                cacheKey,
                from,
                to,
                OpenRouteServiceFailureCategory.InvalidResponse);
        }
    }

    public async Task<GeocodingResult> GeocodeAsync(
        string address,
        string countryCode,
        GeoCoordinate? focus,
        CancellationToken cancellationToken = default)
    {
        var result = await QueryGeocodingAsync(
            "search",
            address,
            countryCode,
            focus,
            1,
            cancellationToken);
        var first = result.Suggestions.FirstOrDefault();
        return first is null
            ? new GeocodingResult(
                null,
                result.FailureCategory ?? OpenRouteServiceFailureCategory.NotFound)
            : new GeocodingResult(new GeoCoordinate(first.Latitude, first.Longitude), null);
    }

    public async Task<AddressSuggestionsResult> GetSuggestionsAsync(
        string address,
        string countryCode,
        GeoCoordinate? focus,
        CancellationToken cancellationToken = default)
        => await QueryGeocodingAsync(
            "autocomplete",
            address,
            countryCode,
            focus,
            5,
            cancellationToken);

    private async Task<AddressSuggestionsResult> QueryGeocodingAsync(
        string endpoint,
        string address,
        string countryCode,
        GeoCoordinate? focus,
        int size,
        CancellationToken cancellationToken)
    {
        address = address.Trim();
        countryCode = countryCode.Trim().ToUpperInvariant();
        if (address.Length < 3)
        {
            return new AddressSuggestionsResult([], null);
        }

        var cacheKey = OpenRouteServiceGeocodingCache.CreateKey(
            endpoint,
            address,
            countryCode,
            focus);
        if (geocodingCache.TryGet(cacheKey, out var cached))
        {
            return cached.Count == 0
                ? new AddressSuggestionsResult(cached, OpenRouteServiceFailureCategory.NotFound)
                : new AddressSuggestionsResult(cached, null);
        }

        var key = GetApiKey();
        if (key is null)
        {
            LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.KeyMissing));
            return FailedGeocoding(OpenRouteServiceFailureCategory.KeyMissing);
        }

        if (!await requestGate.TryAcquireAsync(OpenRouteServiceEndpoint.Geocoding, cancellationToken))
        {
            LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.RateLimited));
            return FailedGeocoding(OpenRouteServiceFailureCategory.RateLimited);
        }

        var query = BuildGeocodingQuery(endpoint, address, countryCode, focus, size);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, query);
            if (!request.Headers.TryAddWithoutValidation("Authorization", key))
            {
                LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.InvalidResponse));
                return FailedGeocoding(OpenRouteServiceFailureCategory.InvalidResponse);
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
                ? new AddressSuggestionsResult(suggestions, OpenRouteServiceFailureCategory.NotFound)
                : new AddressSuggestionsResult(suggestions, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.Unavailable));
            return FailedGeocoding(OpenRouteServiceFailureCategory.Unavailable);
        }
        catch (HttpRequestException)
        {
            LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.Unavailable));
            return FailedGeocoding(OpenRouteServiceFailureCategory.Unavailable);
        }
        catch (IOException)
        {
            LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.Unavailable));
            return FailedGeocoding(OpenRouteServiceFailureCategory.Unavailable);
        }
        catch (JsonException)
        {
            LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.InvalidResponse));
            return FailedGeocoding(OpenRouteServiceFailureCategory.InvalidResponse);
        }
        catch (KeyNotFoundException)
        {
            LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.InvalidResponse));
            return FailedGeocoding(OpenRouteServiceFailureCategory.InvalidResponse);
        }
        catch (IndexOutOfRangeException)
        {
            LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.InvalidResponse));
            return FailedGeocoding(OpenRouteServiceFailureCategory.InvalidResponse);
        }
        catch (InvalidOperationException)
        {
            LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.InvalidResponse));
            return FailedGeocoding(OpenRouteServiceFailureCategory.InvalidResponse);
        }
        catch (FormatException)
        {
            LogUnavailable(LogCategory(OpenRouteServiceFailureCategory.InvalidResponse));
            return FailedGeocoding(OpenRouteServiceFailureCategory.InvalidResponse);
        }
    }

    private static AddressSuggestionsResult FailedGeocoding(OpenRouteServiceFailureCategory category) =>
        new([], category);

    private static OpenRouteServiceFailureCategory GetFailureCategory(System.Net.HttpStatusCode statusCode) =>
        statusCode switch
        {
            System.Net.HttpStatusCode.Gone => OpenRouteServiceFailureCategory.EndpointRetired,
            System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden =>
                OpenRouteServiceFailureCategory.KeyRejected,
            System.Net.HttpStatusCode.TooManyRequests => OpenRouteServiceFailureCategory.RateLimited,
            >= System.Net.HttpStatusCode.InternalServerError => OpenRouteServiceFailureCategory.Unavailable,
            _ => OpenRouteServiceFailureCategory.InvalidResponse
        };

    private static string LogCategory(OpenRouteServiceFailureCategory category) =>
        category switch
        {
            OpenRouteServiceFailureCategory.NotFound => "NotFound",
            OpenRouteServiceFailureCategory.KeyMissing => "KeyMissing",
            OpenRouteServiceFailureCategory.KeyRejected => "KeyRejected",
            OpenRouteServiceFailureCategory.RateLimited => "RateLimited",
            OpenRouteServiceFailureCategory.Unavailable => "Unavailable",
            OpenRouteServiceFailureCategory.EndpointRetired => "EndpointRetired",
            _ => "InvalidResponse"
        };

    private static string BuildGeocodingQuery(
        string endpoint,
        string address,
        string countryCode,
        GeoCoordinate? focus,
        int size)
    {
        var query = $"pelias/v1/{endpoint}?text={Uri.EscapeDataString(address)}" +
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

    private RouteResult ApproximateAndCache(
        string cacheKey,
        GeoCoordinate from,
        GeoCoordinate to,
        OpenRouteServiceFailureCategory failureCategory)
    {
        var fallback = RouteFallback.Calculate(from, to) with
        {
            FailureCategory = failureCategory
        };
        routeCache.Set(cacheKey, timeProvider.GetUtcNow() + RouteCacheTtl, fallback);
        return fallback;
    }

    private static string CoordinateKey(GeoCoordinate coordinate) =>
        $"{Math.Round(coordinate.Latitude, 3).ToString("F3", System.Globalization.CultureInfo.InvariantCulture)}," +
        $"{Math.Round(coordinate.Longitude, 3).ToString("F3", System.Globalization.CultureInfo.InvariantCulture)}";
}
