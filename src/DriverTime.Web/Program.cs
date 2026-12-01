using DriverTime.Web.Components;
using DriverTime.Infrastructure;
using DriverTime.Application;
using DriverTime.Infrastructure.Identity;
using DriverTime.Web;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Localization;
using System.Globalization;
using DriverTime.Web.Resources;

var builder = WebApplication.CreateBuilder(args);

if (builder.Environment.IsProduction() &&
    string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")))
{
    throw new InvalidOperationException(
        "Production requires the ConnectionStrings__DefaultConnection environment variable.");
}

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services
    .AddIdentityCore<ApplicationUser>()
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();
builder.Services.AddScoped<IdentityErrorDescriber, GermanIdentityErrorDescriber>();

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
builder.Services.AddLocalization();
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    var supportedCultures = new[] { new CultureInfo("de"), new CultureInfo("en") };
    options.DefaultRequestCulture = new RequestCulture("de");
    options.SupportedCultures = supportedCultures;
    options.SupportedUICultures = supportedCultures;
    options.RequestCultureProviders =
    [
        new CookieRequestCultureProvider(),
        new AcceptLanguageHeaderRequestCultureProvider()
    ];
});
builder.Services
    .AddAuthentication(options => options.DefaultScheme = IdentityConstants.ApplicationScheme)
    .AddIdentityCookies();
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.Path = "/";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
});
builder.Services.AddAntiforgery(options =>
{
    options.Cookie.Path = "/";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsProduction()
        ? CookieSecurePolicy.Always
        : CookieSecurePolicy.SameAsRequest;
});

builder.Services
    .AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddRazorPages()
    .AddDataAnnotationsLocalization(options =>
    {
        options.DataAnnotationLocalizerProvider =
            (_, factory) => factory.Create(typeof(SharedResources));
    });
builder.Services
    .AddDataProtection()
    .PersistKeysToDbContext<AppDbContext>();

var app = builder.Build();

app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRequestLocalization();
app.UseStaticFiles();
app.UseAuthentication();
app.UseMiddleware<RoleHomeRedirectMiddleware>();
app.UseAuthorization();
app.UseAntiforgery();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }))
    .AllowAnonymous();

app.MapGet("/culture/{culture}", (string culture, string? returnUrl, HttpContext context) =>
{
    var normalizedCulture = culture.ToLowerInvariant() switch
    {
        "de" => "de",
        "en" => "en",
        _ => null
    };

    if (normalizedCulture is null)
    {
        return Results.BadRequest();
    }

    context.Response.Cookies.Append(
        CookieRequestCultureProvider.DefaultCookieName,
        CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(normalizedCulture)),
        new CookieOptions
        {
            Path = "/",
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = !app.Environment.IsDevelopment(),
            IsEssential = true,
            MaxAge = TimeSpan.FromDays(365)
        });

    var localReturnUrl = !string.IsNullOrWhiteSpace(returnUrl) &&
        returnUrl.StartsWith("/", StringComparison.Ordinal) &&
        !returnUrl.StartsWith("//", StringComparison.Ordinal) &&
        !returnUrl.Contains('\\', StringComparison.Ordinal)
            ? returnUrl
            : "/";
    return Results.LocalRedirect(localReturnUrl);
}).AllowAnonymous();

app.MapRazorPages();

var componentEndpoints = app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .RequireAuthorization();
componentEndpoints.Add(endpointBuilder =>
{
    if (endpointBuilder is RouteEndpointBuilder routeEndpoint &&
        routeEndpoint.RoutePattern.RawText == "/")
    {
        endpointBuilder.Metadata.Add(new AllowAnonymousAttribute());
    }
});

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
