namespace DriverTime.Application;

public interface IGeocodingService
{
    Task<AddressSuggestionsResult> GetSuggestionsAsync(
        string address,
        string countryCode,
        GeoCoordinate? focus,
        CancellationToken cancellationToken = default);

    Task<GeocodingResult> GeocodeAsync(
        string address,
        string countryCode,
        GeoCoordinate? focus,
        CancellationToken cancellationToken = default);
}
