using System.Net;
using System.Text;
using System.Text.Json;
using DriverTime.Application;
using DriverTime.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DriverTime.Tests;

public sealed class OpenRouteServiceClientTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Directions_UsesLongitudeLatitudeAndCachesRoundedCoordinates()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, """
            {"routes":[{"summary":{"duration":120.5,"distance":1500}}]}
            """);
        var service = CreateClient(handler);

        var first = await service.GetRouteAsync(
            new GeoCoordinate(51.5001, 7.4001),
            new GeoCoordinate(51.5101, 7.4101));
        var cached = await service.GetRouteAsync(
            new GeoCoordinate(51.5002, 7.4002),
            new GeoCoordinate(51.5102, 7.4102));

        Assert.False(first.IsApproximate);
        Assert.Equal(120.5, first.DurationSeconds);
        Assert.Equal(first, cached);
        Assert.Equal(1, handler.RequestCount);
        Assert.True(handler.HasAuthorizationHeader);
        Assert.Equal(
            "https://api.heigit.org/openrouteservice/v2/directions/driving-car",
            handler.RequestUri);
        Assert.Equal(HttpMethod.Post, handler.RequestMethod);
        using var requestBody = JsonDocument.Parse(handler.RequestBody!);
        var coordinates = requestBody.RootElement.GetProperty("coordinates");
        Assert.Equal(7.4001, coordinates[0][0].GetDouble());
        Assert.Equal(51.5001, coordinates[0][1].GetDouble());
    }

    [Fact]
    public async Task Directions_QuotaResponseUsesApproximateFallback()
    {
        var handler = new RecordingHandler(HttpStatusCode.TooManyRequests, "{}");
        var service = CreateClient(handler);

        var result = await service.GetRouteAsync(
            new GeoCoordinate(51.5, 7.4),
            new GeoCoordinate(51.51, 7.41));

        Assert.True(result.IsApproximate);
        Assert.Equal(OpenRouteServiceFailureCategory.RateLimited, result.FailureCategory);
        Assert.True(result.DurationSeconds > 0);
    }

    [Fact]
    public async Task Directions_410ReturnsEndpointRetiredAndApproximateFallback()
    {
        var handler = new RecordingHandler(HttpStatusCode.Gone, "{}");
        var service = CreateClient(handler);

        var result = await service.GetRouteAsync(
            new GeoCoordinate(51.5, 7.4),
            new GeoCoordinate(51.51, 7.41));

        Assert.Equal(
            "https://api.heigit.org/openrouteservice/v2/directions/driving-car",
            handler.RequestUri);
        Assert.True(result.IsApproximate);
        Assert.Equal(OpenRouteServiceFailureCategory.EndpointRetired, result.FailureCategory);
        Assert.True(result.DurationSeconds > 0);
    }

    [Fact]
    public async Task GeocodingSuggestions_UsesCountryAndRestaurantFocusAndCachesResults()
    {
        var handler = new RecordingHandler(
            HttpStatusCode.OK,
            """
            {"features":[
              {"properties":{"label":"One"},"geometry":{"coordinates":[7.4,51.5]}},
              {"properties":{"label":"Two"},"geometry":{"coordinates":[7.5,51.6]}}
            ]}
            """);
        var service = CreateClient(handler);

        var first = await service.GetSuggestionsAsync(
            "Dortmund",
            "DE",
            new GeoCoordinate(51.5483, 7.5300));
        var repeated = await service.GetSuggestionsAsync(
            "Dortmund",
            "DE",
            new GeoCoordinate(51.5483, 7.5300));

        Assert.Equal(2, first.Suggestions.Count);
        Assert.Equal(first, repeated);
        Assert.Equal(1, handler.RequestCount);
        Assert.True(handler.HasAuthorizationHeader);
        Assert.StartsWith(
            "https://api.heigit.org/pelias/v1/autocomplete?",
            handler.RequestUri);
        Assert.Contains("boundary.country=DE", handler.RequestUri);
        Assert.Contains("size=5", handler.RequestUri);
        Assert.Contains("focus.point.lon=7.53", handler.RequestUri);
        Assert.Contains("focus.point.lat=51.5483", handler.RequestUri);
    }

    [Fact]
    public async Task GeocodingSearch_UsesNewEndpointAndParsesPeliasCoordinates()
    {
        var handler = new RecordingHandler(
            HttpStatusCode.OK,
            """
            {"features":[
              {"properties":{"label":"Hauptstraße 1, Dortmund"},"geometry":{"coordinates":[7.4653,51.5136]}}
            ]}
            """);
        var service = CreateClient(handler);

        var result = await service.GeocodeAsync(
            "Hauptstraße 1, Dortmund",
            "DE",
            new GeoCoordinate(51.5, 7.4));

        Assert.Equal(
            "https://api.heigit.org/pelias/v1/search?text=Hauptstra%C3%9Fe%201%2C%20Dortmund&boundary.country=DE&size=1&focus.point.lon=7.4&focus.point.lat=51.5",
            handler.RequestUri);
        Assert.Equal(HttpMethod.Get, handler.RequestMethod);
        Assert.True(handler.HasAuthorizationHeader);
        Assert.Equal(new GeoCoordinate(51.5136, 7.4653), result.Coordinate);
        Assert.Null(result.FailureCategory);
    }

    [Fact]
    public async Task GeocodingSearch_410ReturnsEndpointRetired()
    {
        var handler = new RecordingHandler(HttpStatusCode.Gone, "{}");
        var service = CreateClient(handler);

        var result = await service.GeocodeAsync("Dortmund", "DE", null);

        Assert.Equal(OpenRouteServiceFailureCategory.EndpointRetired, result.FailureCategory);
        Assert.Null(result.Coordinate);
    }

    [Fact]
    public async Task Geocoding_EncodesSpecialCharactersInAddress()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, """{"features":[]}""");
        var service = CreateClient(handler);

        await service.GetSuggestionsAsync("Straße, Köln", "DE", null);

        Assert.Contains("Stra%C3%9Fe%2C%20K%C3%B6ln", handler.RequestUri);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, OpenRouteServiceFailureCategory.KeyRejected)]
    [InlineData(HttpStatusCode.Forbidden, OpenRouteServiceFailureCategory.KeyRejected)]
    [InlineData(HttpStatusCode.TooManyRequests, OpenRouteServiceFailureCategory.RateLimited)]
    [InlineData(HttpStatusCode.ServiceUnavailable, OpenRouteServiceFailureCategory.Unavailable)]
    [InlineData(HttpStatusCode.BadRequest, OpenRouteServiceFailureCategory.InvalidResponse)]
    public async Task Geocoding_MapsHttpFailuresToSafeCategories(
        HttpStatusCode statusCode,
        OpenRouteServiceFailureCategory expectedCategory)
    {
        var handler = new RecordingHandler(statusCode, "{}");
        var service = CreateClient(handler);

        var result = await service.GeocodeAsync("Dortmund", "DE", null);

        Assert.Equal(expectedCategory, result.FailureCategory);
        Assert.Null(result.Coordinate);
    }

    [Fact]
    public async Task Geocoding_EmptyResponseReturnsNotFound()
    {
        var service = CreateClient(new RecordingHandler(HttpStatusCode.OK, """{"features":[]}"""));

        var result = await service.GeocodeAsync("Dortmund", "DE", null);

        Assert.Equal(OpenRouteServiceFailureCategory.NotFound, result.FailureCategory);
    }

    [Fact]
    public async Task Geocoding_MalformedResponseReturnsInvalidResponse()
    {
        var service = CreateClient(new RecordingHandler(HttpStatusCode.OK, "{"));

        var result = await service.GeocodeAsync("Dortmund", "DE", null);

        Assert.Equal(OpenRouteServiceFailureCategory.InvalidResponse, result.FailureCategory);
    }

    [Fact]
    public async Task Geocoding_NetworkFailureReturnsUnavailable()
    {
        var service = CreateClient(new ThrowingHandler(new HttpRequestException()));

        var result = await service.GeocodeAsync("Dortmund", "DE", null);

        Assert.Equal(OpenRouteServiceFailureCategory.Unavailable, result.FailureCategory);
    }

    [Fact]
    public async Task Geocoding_TimeoutReturnsUnavailable()
    {
        var service = CreateClient(new ThrowingHandler(new TaskCanceledException()));

        var result = await service.GeocodeAsync("Dortmund", "DE", null);

        Assert.Equal(OpenRouteServiceFailureCategory.Unavailable, result.FailureCategory);
    }

    [Fact]
    public async Task Geocoding_MissingKeyReturnsKeyMissingWithoutRequest()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, """{"features":[]}""");
        var service = CreateClient(handler, includeApiKey: false);

        var result = await service.GeocodeAsync("Dortmund", "DE", null);

        Assert.Equal(OpenRouteServiceFailureCategory.KeyMissing, result.FailureCategory);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task Geocoding_LocalLimiterReturnsRateLimited()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, """{"features":[]}""");
        var service = CreateClient(handler, requestGate: new RejectingRequestGate());

        var result = await service.GeocodeAsync("Dortmund", "DE", null);

        Assert.Equal(OpenRouteServiceFailureCategory.RateLimited, result.FailureCategory);
        Assert.Equal(0, handler.RequestCount);
    }

    private static OpenRouteServiceClient CreateClient(
        HttpMessageHandler handler,
        bool includeApiKey = true,
        IOpenRouteServiceRequestGate? requestGate = null)
    {
        var configurationValues = new Dictionary<string, string?>();
        if (includeApiKey)
        {
            configurationValues["OpenRouteService:ApiKey"] = "unit-test-key";
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configurationValues)
            .Build();
        var service = new OpenRouteServiceClient(
            new HttpClient(handler)
            {
                BaseAddress = new Uri("https://api.heigit.org/"),
                Timeout = TimeSpan.FromSeconds(5)
            },
            configuration,
            requestGate ?? new OpenRouteServiceRequestGate(new FixedTimeProvider(Now)),
            new OpenRouteServiceRouteCache(),
            new OpenRouteServiceGeocodingCache(new FixedTimeProvider(Now)),
            new FixedTimeProvider(Now),
            NullLogger<OpenRouteServiceClient>.Instance);
        return service;
    }

    [Theory]
    [InlineData(null, "https://api.heigit.org/")]
    [InlineData("https://routing.example.test/custom", "https://routing.example.test/custom/")]
    public void Infrastructure_UsesConfiguredBaseUrlOrHeiGitDefault(
        string? configuredBaseUrl,
        string expectedBaseAddress)
    {
        var values = new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=drivertime"
        };
        if (configuredBaseUrl is not null)
        {
            values["OpenRouteService:BaseUrl"] = configuredBaseUrl;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        Assert.Equal(
            new Uri(expectedBaseAddress),
            OpenRouteServiceClient.CreateBaseAddress(configuration));
    }

    private sealed class RecordingHandler(HttpStatusCode statusCode, string responseBody) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }
        public bool HasAuthorizationHeader { get; private set; }
        public string? RequestBody { get; private set; }
        public string? RequestUri { get; private set; }
        public HttpMethod? RequestMethod { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            RequestUri = request.RequestUri?.GetComponents(UriComponents.AbsoluteUri, UriFormat.UriEscaped);
            RequestMethod = request.Method;
            HasAuthorizationHeader = request.Headers.Contains("Authorization");
            RequestBody = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "application/json")
            };
        }

    }

    private sealed class RejectingRequestGate : IOpenRouteServiceRequestGate
    {
        public Task<bool> TryAcquireAsync(
            OpenRouteServiceEndpoint endpoint,
            CancellationToken cancellationToken) =>
            Task.FromResult(false);
    }

    private sealed class ThrowingHandler(Exception exception) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromException<HttpResponseMessage>(exception);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
