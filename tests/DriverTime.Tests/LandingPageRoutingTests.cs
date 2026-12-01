using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using DriverTime.Application;
using DriverTime.Web;
using DriverTime.Web.Components;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Globalization;
using System.Xml.Linq;
using Xunit;

namespace DriverTime.Tests;

public sealed class LandingPageRoutingTests
{
    [Fact]
    public async Task AnonymousRootDefaultsToGermanEvenWhenBrowserPrefersEnglish()
    {
        await using var host = await LandingPageTestHost.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.AcceptLanguage.ParseAdd("en");
        using var response = await host.Client.SendAsync(request);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Wissen Sie, wo Ihre Fahrer sind.", html, StringComparison.Ordinal);
        Assert.Contains("<html lang=\"de\">", html, StringComparison.Ordinal);
        Assert.Contains("href=\"/Account/Login\"", html, StringComparison.Ordinal);
        Assert.Contains(">Anmelden", html, StringComparison.Ordinal);
        Assert.Contains("lang=\"de\"", html, StringComparison.Ordinal);
        Assert.Contains("lang=\"en\"", html, StringComparison.Ordinal);
        Assert.Equal(4, System.Text.RegularExpressions.Regex.Matches(html, "class=\"language-flag\"").Count);
        Assert.Contains("property=\"og:image\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AcceptLanguageGermanRendersGermanLandingPage()
    {
        await using var host = await LandingPageTestHost.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.AcceptLanguage.ParseAdd("de");

        using var response = await host.Client.SendAsync(request);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Wissen Sie, wo Ihre Fahrer sind.", html, StringComparison.Ordinal);
        Assert.Contains("<html lang=\"de\">", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EnglishCultureCookieOverridesGermanAcceptLanguageAndSwitcherSetsIt()
    {
        await using var host = await LandingPageTestHost.StartAsync();
        using var switchResponse = await host.Client.GetAsync("/culture/en?returnUrl=%2F");
        Assert.Equal(HttpStatusCode.Redirect, switchResponse.StatusCode);
        Assert.Contains(
            CookieRequestCultureProvider.DefaultCookieName,
            switchResponse.Headers.GetValues("Set-Cookie").Single(),
            StringComparison.Ordinal);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.AcceptLanguage.ParseAdd("de");
        request.Headers.Add("Cookie", switchResponse.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        using var response = await host.Client.SendAsync(request);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Contains("Know where your drivers are.", html, StringComparison.Ordinal);
        Assert.Contains("<html lang=\"en\">", html, StringComparison.Ordinal);
        Assert.Contains("/culture/de?", html, StringComparison.Ordinal);
        Assert.Contains("/culture/en?", html, StringComparison.Ordinal);
    }

    [Fact]
    public void GermanAndEnglishResourceFilesHaveExactlyTheSameKeys()
    {
        var resourcesDirectory = Path.Combine(
            FindRepositoryRoot(),
            "src",
            "DriverTime.Web",
            "Resources");
        var german = ResourceKeys(Path.Combine(resourcesDirectory, "SharedResources.de.resx"));
        var english = ResourceKeys(Path.Combine(resourcesDirectory, "SharedResources.en.resx"));

        Assert.Equal(english.Order(StringComparer.Ordinal), german.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void CoordinateInputParsingIsInvariantUnderGermanCulture()
    {
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            Assert.True(CoordinateTextParser.TryParse("52.520008", out var latitude));
            Assert.Equal(52.520008, latitude);
            Assert.False(CoordinateTextParser.TryParse("52,520008", out _));
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "DriverTime.sln")))
        {
            current = current.Parent;
        }

        return current?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate DriverTime.sln for the landing page test.");
    }

    private static string[] ResourceKeys(string path) =>
        XDocument.Load(path)
            .Root!
            .Elements("data")
            .Select(element => (string)element.Attribute("name")!)
            .ToArray();

    [Fact]
    public async Task AnonymousManagerRouteRedirectsToLogin()
    {
        await using var host = await LandingPageTestHost.StartAsync();
        using var response = await host.Client.GetAsync("/manager");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Account/Login", response.Headers.Location?.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ManagerAtRootRedirectsToManagerDashboard()
    {
        await using var host = await LandingPageTestHost.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("X-Test-Role", AppRoles.Manager);

        using var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/manager", response.Headers.Location?.OriginalString);
    }

    private sealed class LandingPageTestHost : IAsyncDisposable
    {
        private readonly WebApplication app;

        private LandingPageTestHost(WebApplication app, HttpClient client)
        {
            this.app = app;
            Client = client;
        }

        public HttpClient Client { get; }

        public static async Task<LandingPageTestHost> StartAsync()
        {
            var repositoryRoot = FindRepositoryRoot();
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ApplicationName = typeof(App).Assembly.FullName,
                ContentRootPath = repositoryRoot,
                WebRootPath = Path.Combine(repositoryRoot, "src", "DriverTime.Web", "wwwroot"),
                EnvironmentName = Environments.Development
            });
            builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
            builder.Services
                .AddAuthentication(LandingTestAuthenticationHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, LandingTestAuthenticationHandler>(
                    LandingTestAuthenticationHandler.SchemeName,
                    _ => { });
            builder.Services.AddAuthorization();
            builder.Services.AddCascadingAuthenticationState();
            builder.Services.AddLocalization();
            builder.Services.Configure<RequestLocalizationOptions>(options =>
            {
                var supported = new[] { new CultureInfo("de"), new CultureInfo("en") };
                options.DefaultRequestCulture = new RequestCulture("de");
                options.SupportedCultures = supported;
                options.SupportedUICultures = supported;
                options.RequestCultureProviders =
                [
                    new CookieRequestCultureProvider()
                ];
            });
            builder.Services.AddRazorComponents().AddInteractiveServerComponents();
            builder.Services.AddScoped<DriverLocationInterop>();

            var app = builder.Build();
            app.UseStaticFiles();
            app.UseRequestLocalization();
            app.UseAuthentication();
            app.UseMiddleware<RoleHomeRedirectMiddleware>();
            app.UseAuthorization();
            app.UseAntiforgery();
            app.MapGet("/culture/{culture}", (string culture, string? returnUrl, HttpContext context) =>
            {
                var normalized = culture.ToLowerInvariant() switch
                {
                    "de" => "de",
                    "en" => "en",
                    _ => null
                };
                if (normalized is null)
                {
                    return Results.BadRequest();
                }

                context.Response.Cookies.Append(
                    CookieRequestCultureProvider.DefaultCookieName,
                    CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(normalized)),
                    new CookieOptions
                    {
                        Path = "/",
                        HttpOnly = true,
                        SameSite = SameSiteMode.Lax,
                        IsEssential = true
                    });
                return Results.LocalRedirect(returnUrl == "/" ? "/" : "/");
            }).AllowAnonymous();

            var componentEndpoints = app.MapRazorComponents<App>()
                .AddInteractiveServerRenderMode()
                .RequireAuthorization();
            componentEndpoints.Add(endpointBuilder =>
            {
                if (endpointBuilder is RouteEndpointBuilder routeEndpoint &&
                    routeEndpoint.RoutePattern.RawText == "/")
                {
                    endpointBuilder.Metadata.Add(new Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute());
                }
            });

            await app.StartAsync();
            var addresses = app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
                .Features.Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>()!;
            var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            {
                BaseAddress = new Uri(addresses.Addresses.Single())
            };
            return new LandingPageTestHost(app, client);
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await app.DisposeAsync();
        }

    }

    private sealed class LandingTestAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "LandingPageTest";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var role = Request.Headers["X-Test-Role"].ToString();
            if (string.IsNullOrWhiteSpace(role))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, "landing-page-test-user"),
                new Claim(ClaimTypes.Name, "test@example.invalid"),
                new Claim(ClaimTypes.Role, role)
            ],
            Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }

        protected override Task HandleChallengeAsync(AuthenticationProperties properties)
        {
            var returnUrl = $"{Request.PathBase}{Request.Path}{Request.QueryString}";
            Response.Redirect($"/Account/Login?ReturnUrl={Uri.EscapeDataString(returnUrl)}");
            return Task.CompletedTask;
        }
    }
}
