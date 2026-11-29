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
        var (service, apiKey) = CreateClient(handler);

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
        Assert.Equal(apiKey, handler.AuthorizationHeader);
        using var requestBody = JsonDocument.Parse(handler.RequestBody!);
        var coordinates = requestBody.RootElement.GetProperty("coordinates");
        Assert.Equal(7.4001, coordinates[0][0].GetDouble());
        Assert.Equal(51.5001, coordinates[0][1].GetDouble());
    }

    [Fact]
    public async Task Directions_QuotaResponseUsesApproximateFallback()
    {
        var handler = new RecordingHandler(HttpStatusCode.TooManyRequests, "{}");
        var (service, _) = CreateClient(handler);

        var result = await service.GetRouteAsync(
            new GeoCoordinate(51.5, 7.4),
            new GeoCoordinate(51.51, 7.41));

        Assert.True(result.IsApproximate);
        Assert.True(result.DurationSeconds > 0);
    }

    private static (OpenRouteServiceClient Service, string ApiKey) CreateClient(RecordingHandler handler)
    {
        var apiKey = $"unit-test-{Guid.NewGuid():N}";
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OpenRouteService:ApiKey"] = apiKey
            })
            .Build();
        var service = new OpenRouteServiceClient(
            new HttpClient(handler)
            {
                BaseAddress = new Uri("https://api.openrouteservice.org/"),
                Timeout = TimeSpan.FromSeconds(5)
            },
            configuration,
            new OpenRouteServiceRequestGate(new FixedTimeProvider(Now)),
            new OpenRouteServiceRouteCache(),
            new FixedTimeProvider(Now),
            NullLogger<OpenRouteServiceClient>.Instance);
        return (service, apiKey);
    }

    private sealed class RecordingHandler(HttpStatusCode statusCode, string responseBody) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }
        public string? AuthorizationHeader { get; private set; }
        public string? RequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            AuthorizationHeader = request.Headers.GetValues("Authorization").Single();
            RequestBody = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
