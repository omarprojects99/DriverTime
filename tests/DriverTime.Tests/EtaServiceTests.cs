using DriverTime.Application;
using DriverTime.Domain;
using Xunit;

namespace DriverTime.Tests;

public sealed class EtaServiceTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly GeoCoordinate Restaurant = new(51.5, 7.4);
    private static readonly GeoCoordinate Customer = new(51.51, 7.41);
    private static readonly GeoCoordinate Driver = new(51.505, 7.405);

    [Fact]
    public async Task Calculate_ActiveDelivery_UsesLatestPointAndIncludesDoorTime()
    {
        var routes = new FakeRouteService(
            new RouteResult(90, 1000, false),
            new RouteResult(300, 4000, false));
        var service = new EtaService(routes, new FixedTimeProvider(Now));

        var result = await service.CalculateAsync(NewWorkItem(DeliveryStatus.Active, Driver));

        Assert.Equal(Now.AddSeconds(90), result.EstimatedArrivalAtUtc);
        Assert.Equal(Now.AddSeconds(90 + 120 + 300), result.EstimatedReturnAtUtc);
        Assert.False(result.IsEstimateApproximate);
        Assert.Equal(Driver, routes.Requests[0].From);
        Assert.Equal(Customer, routes.Requests[0].To);
    }

    [Fact]
    public async Task Calculate_ReturningDelivery_EstimatesOnlyReturnLeg()
    {
        var routes = new FakeRouteService(new RouteResult(120, 1000, false));
        var service = new EtaService(routes, new FixedTimeProvider(Now));

        var result = await service.CalculateAsync(NewWorkItem(DeliveryStatus.Delivered, Driver));

        Assert.Null(result.EstimatedArrivalAtUtc);
        Assert.Equal(Now.AddMinutes(2), result.EstimatedReturnAtUtc);
        Assert.Equal(Driver, routes.Requests[0].From);
        Assert.Equal(Restaurant, routes.Requests[0].To);
    }

    [Fact]
    public void Recalculation_IsDueOnlyAfterFortyFiveSeconds()
    {
        var service = new EtaService(new FakeRouteService(), new FixedTimeProvider(Now));

        Assert.False(service.IsRecalculationDue(Now, Now.AddSeconds(44)));
        Assert.True(service.IsRecalculationDue(Now, Now.AddSeconds(45)));
        Assert.True(service.IsRecalculationDue(null, Now));
    }

    [Fact]
    public async Task Calculate_RouteServiceFailure_UsesApproximateFallback()
    {
        var service = new EtaService(new FakeRouteService(throwOnCall: true), new FixedTimeProvider(Now));

        var result = await service.CalculateAsync(NewWorkItem(DeliveryStatus.Active, Driver));

        Assert.True(result.IsEstimateApproximate);
        Assert.True(result.EstimatedArrivalAtUtc > Now);
        Assert.True(result.EstimatedReturnAtUtc > result.EstimatedArrivalAtUtc);
    }

    [Fact]
    public async Task Calculate_ApproximateRouteResult_LabelsEtaApproximate()
    {
        var routes = new FakeRouteService(
            new RouteResult(
                90,
                1000,
                true,
                OpenRouteServiceFailureCategory.EndpointRetired),
            new RouteResult(
                300,
                4000,
                true,
                OpenRouteServiceFailureCategory.EndpointRetired));
        var service = new EtaService(routes, new FixedTimeProvider(Now));

        var result = await service.CalculateAsync(NewWorkItem(DeliveryStatus.Active, Driver));

        Assert.True(result.IsEstimateApproximate);
        Assert.True(result.EstimatedArrivalAtUtc > Now);
        Assert.True(result.EstimatedReturnAtUtc > result.EstimatedArrivalAtUtc);
    }

    [Fact]
    public async Task Calculate_ActiveDeliveryWithoutGps_UsesRestaurantAsOrigin()
    {
        var routes = new FakeRouteService(
            new RouteResult(90, 1000, false),
            new RouteResult(300, 4000, false));
        var service = new EtaService(routes, new FixedTimeProvider(Now));

        var result = await service.CalculateAsync(NewWorkItem(DeliveryStatus.Active, null));

        Assert.Equal(Restaurant, routes.Requests[0].From);
        Assert.True(result.IsEstimateApproximate);
    }

    [Fact]
    public async Task Calculate_ActiveDeliveryWithoutCustomerCoordinates_HasNoEstimate()
    {
        var routes = new FakeRouteService();
        var service = new EtaService(routes, new FixedTimeProvider(Now));

        var result = await service.CalculateAsync(
            NewWorkItem(DeliveryStatus.Active, Driver) with { OrderLocation = null });

        Assert.Null(result.EstimatedArrivalAtUtc);
        Assert.Null(result.EstimatedReturnAtUtc);
        Assert.Empty(routes.Requests);
    }

    private static DeliveryEtaWorkItem NewWorkItem(DeliveryStatus status, GeoCoordinate? driverLocation) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Driver",
            status == DeliveryStatus.Delivered ? DriverStatus.Returning : DriverStatus.OnDelivery,
            status,
            "Customer address",
            Customer,
            Restaurant,
            driverLocation,
            Now,
            null,
            null,
            null,
            null,
            8);

    private sealed class FakeRouteService(params RouteResult[] results) : IRouteService
    {
        private int callIndex;

        public FakeRouteService(bool throwOnCall) : this([]) => ThrowOnCall = throwOnCall;

        public bool ThrowOnCall { get; }
        public List<(GeoCoordinate From, GeoCoordinate To)> Requests { get; } = [];

        public Task<RouteResult> GetRouteAsync(
            GeoCoordinate from,
            GeoCoordinate to,
            CancellationToken cancellationToken = default)
        {
            Requests.Add((from, to));
            if (ThrowOnCall)
            {
                throw new HttpRequestException("route failure");
            }

            var result = results[callIndex++];
            return Task.FromResult(result);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
