# DriverTime

DriverTime helps restaurants coordinate delivery orders with their own drivers. Drivers share their location during active deliveries, while managers can monitor driver status and estimated return times to time the kitchen's next order.

## Prerequisites

- .NET 10 SDK

Leaflet 1.9.4 is served from the web project's static files. Map tiles use the public OpenStreetMap tile server; it requires internet access and is intended for light use. Configure the database connection through user secrets or environment variables. Location-point retention defaults to 30 days and can be changed with `Retention:LocationPointDays`.

OpenRouteService routing and address geocoding use the `OpenRouteService:ApiKey` configuration key. Keep the key in User Secrets for local development; without it, ETAs use the approximate straight-line fallback and geocoding reports no location. The geocoding country filter defaults to `DE` and can be changed with `Geocoding:CountryCode`. Requests are rate-limited locally.

Before running this version against a database, apply the new delivery ETA columns:

```powershell
dotnet ef database update --project src/DriverTime.Infrastructure/DriverTime.Infrastructure.csproj --startup-project src/DriverTime.Web/DriverTime.Web.csproj
```

## Build

From the repository root:

```powershell
dotnet build
```

## Run

Start the Blazor Web App with:

```powershell
dotnet run --project src/DriverTime.Web
```

## Test

Run the xUnit test project with:

```powershell
dotnet test
```
