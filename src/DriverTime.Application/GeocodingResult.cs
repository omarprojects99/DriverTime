namespace DriverTime.Application;

public enum OpenRouteServiceFailureCategory
{
    NotFound,
    KeyMissing,
    KeyRejected,
    RateLimited,
    Unavailable,
    InvalidResponse,
    EndpointRetired
}

public sealed record GeocodingResult(
    GeoCoordinate? Coordinate,
    OpenRouteServiceFailureCategory? FailureCategory)
{
    public bool Succeeded => Coordinate is not null;
}

public sealed record AddressSuggestionsResult(
    IReadOnlyList<AddressSuggestion> Suggestions,
    OpenRouteServiceFailureCategory? FailureCategory);
