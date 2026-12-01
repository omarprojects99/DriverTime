# Deploy DriverTime to Render and Neon

This deployment uses a Render free Docker web service and a Neon PostgreSQL database. The application does not apply migrations at startup.

## 1. Create the Neon database

1. Create a PostgreSQL project in Neon.
2. Copy its pooled or direct connection string from the Neon dashboard. Keep it private.
3. Do not put the connection string in source files or commit it.

## 2. Apply database migrations from your PC

Apply migrations before the first production startup. In PowerShell, enter the Neon connection string without printing it:

```powershell
$env:ConnectionStrings__DefaultConnection = Read-Host "Neon PostgreSQL connection string"
dotnet ef database update `
  --project src/DriverTime.Infrastructure/DriverTime.Infrastructure.csproj `
  --startup-project src/DriverTime.Web/DriverTime.Web.csproj `
  --context AppDbContext `
  --connection "$env:ConnectionStrings__DefaultConnection"
Remove-Item Env:ConnectionStrings__DefaultConnection
```

The `--connection` argument overrides the design-time context connection. This command applies all pending migrations, including `PersistDataProtectionKeys`; it is not run by the deployed application. Back up the database before applying schema changes.

If you are preparing the Data Protection migration locally, generate it with:

```powershell
dotnet ef migrations add PersistDataProtectionKeys `
  --project src/DriverTime.Infrastructure/DriverTime.Infrastructure.csproj `
  --startup-project src/DriverTime.Web/DriverTime.Web.csproj `
  --context AppDbContext
```

The migration creates the `DataProtectionKeys` table. Do not deploy the application against the database until the migration is applied: authentication keys need this table to persist across restarts.

## 3. Create and configure the Render service

1. In Render, choose **New → Blueprint** and connect the private GitHub repository containing DriverTime.
2. Select the repository and deploy the Blueprint from its root. `render.yaml` configures the Docker service, free plan, and `/health` check.
3. Set the Blueprint's environment values:
   - `ConnectionStrings__DefaultConnection`: the Neon connection string.
   - `OpenRouteService__ApiKey`: your HeiGIT key, if routing/geocoding is enabled.
   - `OpenRouteService__BaseUrl`: `https://api.heigit.org` (the application default).
   - `Geocoding__CountryCode`: `DE` (the application default).
   - `Bootstrap__ManagerEmail`, `Bootstrap__ManagerPassword`, and `Bootstrap__RestaurantName`: the initial manager and restaurant values. Set these before the first startup if the database has no manager.
   - `ASPNETCORE_ENVIRONMENT`: `Production` (set by the Blueprint).
4. Enter connection strings, keys, and the bootstrap password only in Render's environment UI. The bootstrap variables are used only when there is no Manager user; the application does not log the password. Remove the bootstrap password from the service environment after creating the first manager.

`PORT` is supplied by Render. The container listens on `0.0.0.0:$PORT` and uses port 8080 when `PORT` is absent.

## 4. First manager bootstrap

Set all three `Bootstrap__...` variables before the first production startup. Once roles and the initial restaurant/manager have been created, subsequent starts leave existing accounts unchanged. Remove `Bootstrap__ManagerPassword` from Render after the account is created. If bootstrap configuration is missing, the service starts without demo data, but no one can sign in as a manager until an account is provisioned.

Manager and Driver roles are ensured during startup in every environment. Demo users and demo restaurant data are created only in Development.

## 5. Verify the deployment

1. Open `https://<your-service>.onrender.com/health`; it should return HTTP 200 without querying Neon.
2. Open `/Account/Login`, confirm the login page renders, and verify sign-in redirects to the correct Manager or Driver page.
3. Confirm the login and logout flow works over HTTPS, and that location, map, and ETA features work after signing in.
4. Review Render logs for startup/database availability errors. Logs report failure categories only, not credentials.

Render terminates TLS before forwarding requests to the container. DriverTime processes the forwarded protocol and client address, uses HTTPS-only Secure cookies in Production, enables HSTS, and serves the login as a normal server-rendered Razor Page with antiforgery protection.

## Free-plan limitations

- Free web services spin down after 15 minutes without inbound traffic; the next request can be delayed while the service starts.
- Free instances can restart, and their local filesystem is ephemeral. Do not store uploads, Data Protection keys, or other durable state on the container disk.
- Data Protection keys are stored in PostgreSQL so authentication cookies remain valid across container restarts.
- Neon free-plan availability and compute limits are separate from Render's limits; consult the current Neon plan details.
