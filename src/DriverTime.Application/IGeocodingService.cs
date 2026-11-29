namespace DriverTime.Application;

public interface IGeocodingService
{
    Task<GeoCoordinate?> GeocodeAsync(
        string address,
        string countryCode,
        GeoCoordinate? focus,
        CancellationToken cancellationToken = default);
}
