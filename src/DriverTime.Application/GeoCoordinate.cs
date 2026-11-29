namespace DriverTime.Application;

public sealed record GeoCoordinate(double Latitude, double Longitude);

public sealed record RouteResult(
    double DurationSeconds,
    double DistanceMeters,
    bool IsApproximate,
    OpenRouteServiceFailureCategory? FailureCategory = null);

public sealed record GeocodingSettings(string CountryCode);
