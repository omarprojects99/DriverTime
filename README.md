# DriverTime

DriverTime helps restaurants coordinate delivery orders with their own drivers. Drivers share their location during active deliveries, while managers can monitor driver status and estimated return times to time the kitchen's next order.

## Prerequisites

- .NET 10 SDK

Leaflet 1.9.4 is served from the web project's static files. Map tiles use the public OpenStreetMap tile server; it requires internet access and is intended for light use. Configure the database connection through user secrets or environment variables. Location-point retention defaults to 30 days and can be changed with `Retention:LocationPointDays`.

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
