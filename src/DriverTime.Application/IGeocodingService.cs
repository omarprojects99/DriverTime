namespace DriverTime.Application;

public interface IGeocodingService
{
    Task<IReadOnlyList<AddressSuggestion>> GetSuggestionsAsync(
        string address,
        string countryCode,
        GeoCoordinate? focus,
        CancellationToken cancellationToken = default);

    Task<GeoCoordinate?> GeocodeAsync(
        string address,
        string countryCode,
        GeoCoordinate? focus,
        CancellationToken cancellationToken = default);
}
