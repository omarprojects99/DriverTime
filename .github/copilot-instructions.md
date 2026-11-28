# Copilot instructions for DriverTime

Save this file in your repository as `.github/copilot-instructions.md`.

## Project
DriverTime is a web app for restaurants with their own delivery drivers.
Managers see where each driver is and when the driver will be back, so the kitchen can start the next order at the right time.

## Stack
- .NET 10 (LTS), C#, ASP.NET Core
- Blazor Web App, Interactive Server render mode
- SignalR for realtime driver location
- EF Core with PostgreSQL (Npgsql). SQLite is allowed for local development.
- ASP.NET Core Identity with roles: Manager, Driver
- Leaflet.js with OpenStreetMap tiles (via JS interop)
- OpenRouteService API for route time and distance
- xUnit for tests

## Solution structure
- `src/DriverTime.Domain`: entities and enums, no dependencies
- `src/DriverTime.Application`: services and interfaces (DeliveryService, EtaService, AlertService)
- `src/DriverTime.Infrastructure`: EF Core DbContext, migrations, OpenRouteService client
- `src/DriverTime.Web`: Blazor UI, SignalR hub, Identity setup
- `tests/DriverTime.Tests`: xUnit tests

## Coding rules
- Use async/await everywhere for I/O. Pass CancellationToken where possible.
- Use dependency injection. No `new` for services.
- Keep business logic out of Blazor components. Components call services in Application.
- Use nullable reference types. No warnings.
- Use DTOs or records for data sent to the UI and over SignalR. Do not send EF entities.
- Use EF Core migrations. Never edit the database by hand.
- Never hardcode secrets or API keys. Use User Secrets locally and environment variables in production.
- Validate all input on the server. Check that the user's RestaurantId matches the data they access.
- Use UTC for all stored timestamps (`DateTime` in UTC or `DateTimeOffset`).
- Keep methods short and names clear. Add short comments only where logic is not obvious.

## Domain
- Entities: Restaurant, Driver, Order, Delivery, DeliveryOrder, LocationPoint.
- Driver status: AtRestaurant, OnDelivery, Returning.
- ETA to return = remaining route time to last stop + about 2 minutes at the door + route time back to the restaurant.
- Recalculate ETA every 30 to 60 seconds, not on every GPS point, to stay inside free API limits. Cache results.

## Privacy (GDPR)
- Track location only while a delivery is active.
- Delete LocationPoint rows older than 30 days (background service).
- Drivers must see clearly when tracking is on.

## Testing
- Write xUnit tests for EtaService and status transitions.
- Mock external APIs (OpenRouteService) in tests.

## When unsure
Ask a short question or state your assumption before generating a lot of code. Do not invent package names or API endpoints; say if you are not sure.
