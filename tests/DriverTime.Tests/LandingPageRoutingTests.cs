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
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace DriverTime.Tests;

public sealed class LandingPageRoutingTests
{
    [Fact]
    public async Task AnonymousRootRendersLandingPageAndMetadata()
    {
        await using var host = await LandingPageTestHost.StartAsync();
        using var response = await host.Client.GetAsync("/");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Know where your drivers are.", html, StringComparison.Ordinal);
        Assert.Contains("href=\"/Account/Login\"", html, StringComparison.Ordinal);
        Assert.Contains(">Log in", html, StringComparison.Ordinal);
        Assert.Contains("<title>DriverTime | Delivery operations, made simple</title>", html, StringComparison.Ordinal);
        Assert.Contains("property=\"og:image\"", html, StringComparison.Ordinal);
    }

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
            builder.Services.AddRazorComponents().AddInteractiveServerComponents();
            builder.Services.AddScoped<DriverLocationInterop>();

            var app = builder.Build();
            app.UseStaticFiles();
            app.UseAuthentication();
            app.UseMiddleware<RoleHomeRedirectMiddleware>();
            app.UseAuthorization();
            app.UseAntiforgery();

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
