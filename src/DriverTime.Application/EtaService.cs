using DriverTime.Domain;

namespace DriverTime.Application;

public sealed class EtaService(IRouteService routeService, TimeProvider timeProvider) : IEtaService
{
    private static readonly TimeSpan RecalculationInterval = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan DoorStop = TimeSpan.FromMinutes(2);

    public bool IsRecalculationDue(DateTimeOffset? lastCalculatedAtUtc, DateTimeOffset nowUtc) =>
        lastCalculatedAtUtc is null || nowUtc - lastCalculatedAtUtc >= RecalculationInterval;

    public async Task<DeliveryEtaResult> CalculateAsync(
        DeliveryEtaWorkItem delivery,
        CancellationToken cancellationToken = default)
    {
        var nowUtc = timeProvider.GetUtcNow();
        if (delivery.DeliveryStatus == DeliveryStatus.Active && delivery.OrderLocation is not null)
        {
            var origin = delivery.DriverLocation ?? delivery.RestaurantLocation;
            var outbound = await GetRouteSafelyAsync(origin, delivery.OrderLocation, cancellationToken);
            var inbound = await GetRouteSafelyAsync(
                delivery.OrderLocation,
                delivery.RestaurantLocation,
                cancellationToken);
            var arrival = nowUtc.AddSeconds(outbound.DurationSeconds);
            var back = arrival.Add(DoorStop).AddSeconds(inbound.DurationSeconds);
            return new DeliveryEtaResult(
                arrival,
                back,
                delivery.DriverLocation is null || outbound.IsApproximate || inbound.IsApproximate,
                nowUtc);
        }

        if (delivery.DeliveryStatus == DeliveryStatus.Delivered && delivery.DriverLocation is not null)
        {
            var route = await GetRouteSafelyAsync(
                delivery.DriverLocation,
                delivery.RestaurantLocation,
                cancellationToken);
            return new DeliveryEtaResult(
                null,
                nowUtc.AddSeconds(route.DurationSeconds),
                route.IsApproximate,
                nowUtc);
        }

        return new DeliveryEtaResult(null, null, false, nowUtc);
    }

    private async Task<RouteResult> GetRouteSafelyAsync(
        GeoCoordinate from,
        GeoCoordinate to,
        CancellationToken cancellationToken)
    {
        try
        {
            return await routeService.GetRouteAsync(from, to, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return RouteFallback.Calculate(from, to);
        }
        catch (HttpRequestException)
        {
            return RouteFallback.Calculate(from, to);
        }
        catch (IOException)
        {
            return RouteFallback.Calculate(from, to);
        }
        catch (TimeoutException)
        {
            return RouteFallback.Calculate(from, to);
        }
    }
}

public static class RouteFallback
{
    private const double EarthRadiusMeters = 6_371_000;
    private const double DetourFactor = 1.3;
    private const double AverageSpeedMetersPerSecond = 30_000d / 3_600d;

    public static RouteResult Calculate(GeoCoordinate from, GeoCoordinate to)
    {
        var latitudeDelta = ToRadians(to.Latitude - from.Latitude);
        var longitudeDelta = ToRadians(to.Longitude - from.Longitude);
        var fromLatitude = ToRadians(from.Latitude);
        var toLatitude = ToRadians(to.Latitude);
        var haversine = Math.Pow(Math.Sin(latitudeDelta / 2), 2) +
            Math.Cos(fromLatitude) * Math.Cos(toLatitude) *
            Math.Pow(Math.Sin(longitudeDelta / 2), 2);
        var distanceMeters = 2 * EarthRadiusMeters *
            Math.Asin(Math.Min(1, Math.Sqrt(haversine))) * DetourFactor;

        return new RouteResult(
            distanceMeters / AverageSpeedMetersPerSecond,
            distanceMeters,
            true);
    }

    private static double ToRadians(double degrees) => degrees * Math.PI / 180;
}
