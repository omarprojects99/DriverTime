namespace DriverTime.Application;

public interface IRouteService
{
    Task<RouteResult> GetRouteAsync(
        GeoCoordinate from,
        GeoCoordinate to,
        CancellationToken cancellationToken = default);
}
