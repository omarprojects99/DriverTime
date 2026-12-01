using DriverTime.Web.Components;
using DriverTime.Infrastructure;
using DriverTime.Application;
using DriverTime.Infrastructure.Identity;
using DriverTime.Web;
using Microsoft.AspNetCore.Identity;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services
    .AddIdentityCore<ApplicationUser>()
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

builder.Services.AddScoped<IUserClaimsPrincipalFactory<ApplicationUser>, ApplicationUserClaimsPrincipalFactory>();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddScoped<IManagerService, ManagerService>();
builder.Services.AddScoped<IDriverService, DriverService>();
builder.Services.AddScoped<IManagerDashboardService, ManagerDashboardService>();
builder.Services.AddScoped<IEtaService, EtaService>();
builder.Services.AddScoped<DeliveryEtaProcessor>();
builder.Services.AddScoped<DriverLocationInterop>();
builder.Services.AddScoped<LiveMapInterop>();
builder.Services.AddSingleton(TimeProvider.System);
var geocodingCountryCode = builder.Configuration["Geocoding:CountryCode"];
builder.Services.AddSingleton(new GeocodingSettings(
    string.IsNullOrWhiteSpace(geocodingCountryCode)
        ? "DE"
        : geocodingCountryCode.Trim().ToUpperInvariant()));
builder.Services.AddHostedService<LocationPointRetentionWorker>();
builder.Services.AddHostedService<DeliveryEtaWorker>();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAuthorization();
builder.Services
    .AddAuthentication(options => options.DefaultScheme = IdentityConstants.ApplicationScheme)
    .AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.Path = "/";
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
});

builder.Services
    .AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddRazorPages();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapRazorPages();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapPost(
        "/Account/Logout/Submit",
        async (
            SignInManager<ApplicationUser> signInManager) =>
        {
            await signInManager.SignOutAsync();
            return Results.LocalRedirect("/Account/Login");
        })
    .RequireAuthorization();

await IdentityDataSeeder.SeedAsync(app.Services, app.Configuration, app.Environment);

app.Run();
