# DriverTime

DriverTime helps restaurants coordinate delivery orders with their own drivers. Drivers share their location during active deliveries, while managers can monitor driver status and estimated return times to time the kitchen's next order.

## Prerequisites

- .NET 10 SDK

Leaflet 1.9.4 is served from the web project's static files. Map tiles use the public OpenStreetMap tile server; it requires internet access and is intended for light use. Configure the database connection through user secrets or environment variables. Location-point retention defaults to 30 days and can be changed with `Retention:LocationPointDays`.

### HeiGIT API configuration

The client uses `https://api.heigit.org` by default. Configuration keys:

| Key | Default | Purpose |
| --- | --- | --- |
| `OpenRouteService:BaseUrl` | `https://api.heigit.org` | HeiGIT API base URL |
| `OpenRouteService:ApiKey` | — | API key, sent only in the Authorization header |
| `Geocoding:CountryCode` | `DE` | Country restriction for address search |

Set `OpenRouteService:ApiKey` in User Secrets for local development or as the `OpenRouteService__ApiKey` environment variable in production. The base URL can be overridden with `OpenRouteService:BaseUrl` or `OpenRouteService__BaseUrl`.

The client calls `openrouteservice/v2/directions/driving-car` for routes, `pelias/v1/search` for address geocoding, and `pelias/v1/autocomplete` for suggestions. Without a key or when routing is unavailable, ETAs use the approximate straight-line fallback; geocoding returns a categorized failure. Requests are rate-limited locally.

### UI assets

The interface uses locally served CSS, JavaScript, and SVG assets. The inline icon artwork in the shared `Icon` component is based on Lucide icons, distributed under the ISC License. See [Lucide's license](https://lucide.dev/license) for the license text.

Before running this version against a database, apply pending migrations:

```powershell
dotnet ef database update --project src/DriverTime.Infrastructure/DriverTime.Infrastructure.csproj --startup-project src/DriverTime.Web/DriverTime.Web.csproj
```

## Deployment

Render and Neon deployment instructions, including production environment variables and applying migrations from your PC, are in [docs/DEPLOY.md](docs/DEPLOY.md). Production reads its connection string from `ConnectionStrings__DefaultConnection`; migrations are never applied automatically at startup.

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
