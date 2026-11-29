namespace DriverTime.Application;

public enum GeocodingFailureCategory
{
    NotFound,
    KeyMissing,
    KeyRejected,
    RateLimited,
    Unavailable,
    InvalidResponse
}

public sealed record GeocodingResult(
    GeoCoordinate? Coordinate,
    GeocodingFailureCategory? FailureCategory)
{
    public bool Succeeded => Coordinate is not null;
}

public sealed record AddressSuggestionsResult(
    IReadOnlyList<AddressSuggestion> Suggestions,
    GeocodingFailureCategory? FailureCategory);
