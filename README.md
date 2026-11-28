# DriverTime

DriverTime helps restaurants coordinate delivery orders with their own drivers. Drivers share their location during active deliveries, while managers can monitor driver status and estimated return times to time the kitchen's next order.

## Prerequisites

- .NET 10 SDK

The initial solution setup has no database, map, or external API dependencies.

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
