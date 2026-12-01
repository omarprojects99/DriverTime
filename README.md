# DriverTime

**Live delivery-driver tracking and automatic return-time estimates for restaurants.**

Restaurant managers often phone their drivers to ask where they are, so they can time the next order. DriverTime replaces those calls. The driver's phone shares its position during a delivery, and the manager sees a live map, the time left to deliver, the time until the driver is back, and an alert when it is time to start cooking the next order.

Built with .NET 10, Blazor, Entity Framework Core, PostgreSQL and OpenStreetMap. It runs on free tiers only.

<!-- Add 2 or 3 screenshots or a short GIF here: manager dashboard (desktop), driver page (phone), dark theme -->
<!-- ![Manager dashboard](docs/screenshots/manager-dashboard.png) -->
<!-- ![Driver page](docs/screenshots/driver-phone.png) -->

<!-- Live demo: add the link after deployment -->

## Features

**Manager**
- Live map with every driver on an active delivery, updated every few seconds
- Automatic **time to arrival** and **time until the driver is back**, with clock times (Europe/Berlin)
- **Next-order alert** that fires once, a configurable number of minutes before the driver returns
- Signal state: a driver with no GPS point for 60 seconds is shown as "No signal" and the estimate is marked as outdated
- KPI cards, driver cards with status badges, and a map that centers on a driver when selected
- Driver management: create, edit, deactivate and reactivate (a deactivated driver cannot sign in)
- Order management: create, edit while new, cancel, assign to a driver, filter by status
- Address search with suggestions and automatic geocoding, with a manual fallback for coordinates
- Restaurant settings: name, location and the prep time that drives the alert

**Driver**
- Phone-first page with large buttons and one clear action at a time: Start delivery, Delivered, Back at restaurant, or Cancel
- GPS sharing only while a delivery is active, with a visible "Location sharing is ON" indicator
- Works without GPS: the delivery buttons still work if permission is denied or the signal is lost
- Only one open delivery per driver, enforced in the domain and by a database constraint

**Platform**
- Role-based access (Manager, Driver) with ASP.NET Core Identity
- Multi-restaurant data isolation enforced on the server
- Light, dark and system themes; responsive from 360 px to desktop; installable as a PWA (web manifest)
- Languages: German by default, with English available through the DE | EN language switcher
- Accessible markup: labels, keyboard navigation in dialogs and the address list, visible focus, live regions for status changes

## Tech stack

| Area | Technology |
|---|---|
| Framework | .NET 10, ASP.NET Core, Blazor Web App (interactive server rendering) |
| Data | Entity Framework Core 10, PostgreSQL (Npgsql), code-first migrations |
| Auth | ASP.NET Core Identity, cookie authentication, role-based authorization, antiforgery |
| Live updates | In-memory, restaurant-scoped broadcaster over the Blazor Server connection |
| Maps | Leaflet with OpenStreetMap tiles, all assets served locally (no CDN) |
| Routing and geocoding | OpenRouteService (HeiGIT) with a local fallback estimate |
| Background work | Hosted services for ETA recalculation and data retention |
| Tests | xUnit, fake HTTP handlers, headless-browser tests with Playwright |
| UI | Own CSS design system with tokens, light and dark themes, no CSS framework |
| Delivery | Docker (multi-stage), Render blueprint, Neon PostgreSQL, health check |

## Architecture

The solution is layered, with dependencies pointing inwards:

```
DriverTime.Domain          Entities, enums, status rules (no dependencies)
DriverTime.Application     Services, DTOs and interfaces: ETA, alerts, geocoding, dashboards
DriverTime.Infrastructure  EF Core, repositories, OpenRouteService client, workers, migrations
DriverTime.Web             Blazor UI, Identity, login page, hosted services, composition root
DriverTime.Tests           Unit, service and browser tests
```

Design decisions:

- **Business rules live in the domain and application layers.** Delivery status transitions are methods on the entity and reject invalid changes. Blazor components only call services.
- **Server-side tenant isolation.** Every query and command is scoped by the signed-in user's restaurant, so one restaurant can never read or change another's data, even by guessing an Id.
- **Graceful degradation.** If the routing service fails, is rate-limited or has no key, estimates fall back to a straight-line calculation and are labeled "approximate". Failures are categorized (not found, key missing, key rejected, rate limited, endpoint retired, unavailable) and shown with a clear message.
- **Rate-limit awareness.** Route and geocoding calls are cached by rounded coordinates, throttled with a local limiter, and recalculated at most every 45 seconds per delivery.
- **Idempotent alerts.** The next-order alert is claimed in the database, so it is sent exactly once, even after a restart.
- **Testable time.** All time-dependent logic uses `TimeProvider`.
- **Resilient background work.** Workers create a scope per run, stop cleanly, and retry on transient database errors (important with a serverless database that wakes up slowly).

## How the estimate works

```
While delivering:  arrival = route(driver -> customer)
                   back    = arrival + 2 min at the door + route(customer -> restaurant)
While returning:   back    = route(driver -> restaurant)
Alert:             when (back - prep time) is reached, once per delivery
```

If a route cannot be fetched, the straight-line distance is multiplied by 1.3 and divided by an average speed of 30 km/h, and the result is labeled approximate.

## Security and privacy

- Passwords and keys never live in the repository: User Secrets locally, environment variables in production
- Location is collected only during an active delivery, rejected otherwise, readable only by managers of the same restaurant, and deleted after 30 days by a retention job
- Server-side validation on every command, antiforgery protection on forms, secure cookies, HSTS and forwarded-header handling behind a reverse proxy
- Data Protection keys are stored in the database, so sessions survive restarts and redeploys
- No demo data in production: the first manager is created once from environment variables, and the demo seeder runs in Development only
- The API key is sent in a request header, never in a URL, and is never logged

## Testing

90+ automated tests, stable across repeated full runs, cover:
- delivery and order status rules, and restaurant isolation
- ETA calculation, the 45-second recalculation limit and the one-time alert
- the routing and geocoding clients, using fake HTTP handlers for every failure category
- the sign-in cookie flow
- the live map and the responsive pages in a headless browser, in light and dark themes, at phone and desktop widths, using a fake authenticated user

```bash
dotnet test
```

## Configuration

| Setting | Purpose |
|---|---|
| `ConnectionStrings:DefaultConnection` | PostgreSQL connection string |
| `OpenRouteService:ApiKey` | Optional. Without it, estimates are labeled approximate |
| `OpenRouteService:BaseUrl` | Defaults to `https://api.heigit.org` |
| `Geocoding:CountryCode` | Defaults to `DE` |
| `Retention:LocationPointDays` | Days to keep location points, default 30 |
| `Bootstrap:ManagerEmail`, `Bootstrap:ManagerPassword`, `Bootstrap:RestaurantName` | One-time creation of the first manager in production |

In production, use environment variables with double underscores (for example `ConnectionStrings__DefaultConnection`).

## Getting started

Requirements: .NET 10 SDK, a PostgreSQL database (a free Neon project works), and optionally a free OpenRouteService API key.

```bash
git clone https://github.com/omarprojects99/DriverTime.git
cd DriverTime

dotnet user-secrets init --project src/DriverTime.Web
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<your connection string>" --project src/DriverTime.Web
dotnet user-secrets set "OpenRouteService:ApiKey" "<optional key>" --project src/DriverTime.Web
dotnet user-secrets set "Seed:ManagerPassword" "<demo password>" --project src/DriverTime.Web
dotnet user-secrets set "Seed:DriverPassword" "<demo password>" --project src/DriverTime.Web

dotnet ef database update --project src/DriverTime.Infrastructure --startup-project src/DriverTime.Web
dotnet run --project src/DriverTime.Web --launch-profile http
```

In Development, the demo users `manager@drivertime.local` and `driver@drivertime.local` are created from the seed passwords. To try the tracking on one machine, open the manager in a normal window and the driver in a private window, and fake the driver's location in the browser developer tools (Sensors panel).

## Deployment

The repository includes a multi-stage `Dockerfile`, a `render.yaml` blueprint for a free Render web service, a `/health` endpoint, and a step-by-step guide in [`docs/DEPLOY.md`](docs/DEPLOY.md). The free plan sleeps after 15 minutes without traffic and has no persistent disk, which is why sessions and data live in the database.

## Engineering notes

Problems solved while building it, and what they taught me:

- **A retired third-party API.** The routing and geocoding host started returning HTTP 410 Gone. I traced it to the provider's migration to a new host, made the base URL configurable, and added a dedicated failure category so a retired endpoint is reported clearly instead of as a generic error.
- **Cookie sign-in with interactive rendering.** A sign-in cookie can only be set during a normal HTTP request, so the login is a server-rendered page outside the interactive router, with antiforgery protection.
- **Leaflet inside a Blazor component.** The map container must exist before the script starts and must not be re-rendered by the framework, so it is created once after the first render, with an explicit status line and disposal on teardown.
- **Key-type design.** Identity uses string keys while the business entities use GUIDs. I caught the mismatch before the first deployment and regenerated a single clean migration instead of converting columns.
- **Deterministic browser tests.** An intermittent test failure came from typing before the page's live connection was ready. The test now waits for explicit readiness signals, and the suite passes repeatedly.

## Roadmap

- Batching several orders per delivery
- Delivery history and reports
- Learning delivery times from past deliveries (ML.NET)
- Customer tracking link
- Keeping the screen awake on the driver's phone during a delivery

## Credits and licenses

Map data © OpenStreetMap contributors. Maps by Leaflet (BSD-2-Clause). Icons from Lucide (ISC). Routing and geocoding by OpenRouteService / HeiGIT.

## Author

omar benhajsaid — business informatics graduate, building with .NET.

Portfolio: https://omarbenhajsaid.vercel.app
GitHub: https://github.com/omarprojects99
LinkedIn: https://linkedin.com/in/omar-benhajsaid-620094266
