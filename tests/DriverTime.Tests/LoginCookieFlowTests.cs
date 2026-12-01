using System.Diagnostics;
using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using DriverTime.Application;
using DriverTime.Infrastructure.Identity;
using DriverTime.Web;
using DriverTime.Web.Components;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;
using Xunit;

namespace DriverTime.Tests;

public sealed class LoginCookieFlowTests
{
    [Fact]
    public async Task LoginFormPostsWithAntiforgeryAndIssuesManagerCookie()
    {
        await using var host = await LoginTestHost.StartAsync();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Channel = "chrome",
            Headless = true
        });
        var page = await browser.NewPageAsync();
        var browserResponse = await page.GotoAsync($"{host.Address}/Account/Login");
        Assert.Equal(200, browserResponse?.Status);
        Assert.Equal("Log in - DriverTime", await page.TitleAsync());
        await page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Welcome back" }).WaitForAsync();
        Assert.Equal(0, await page.GetByText("That route went off course", new PageGetByTextOptions { Exact = true }).CountAsync());

        var directory = Path.Combine(Path.GetTempPath(), $"drivertime-login-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var cookieJar = Path.Combine(directory, "cookies.txt");
            var loginHtml = Path.Combine(directory, "login.html");
            var responseHeaders = Path.Combine(directory, "headers.txt");
            var responseBody = Path.Combine(directory, "response.html");

            var getStatus = await RunCurlAsync(
                "-sS", "-c", cookieJar, "-o", loginHtml, "-w", "%{http_code}",
                $"{host.Address}/Account/Login");
            Assert.Equal("200", getStatus.Trim());

            var html = await File.ReadAllTextAsync(loginHtml);
            Assert.Contains("method=\"post\"", html, StringComparison.OrdinalIgnoreCase);
            var tokenMatch = Regex.Match(
                html,
                "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
                RegexOptions.IgnoreCase);
            Assert.True(tokenMatch.Success, "The static login form did not render an antiforgery token.");

            var postStatus = await RunCurlAsync(
                "-sS", "-D", responseHeaders, "-b", cookieJar, "-c", cookieJar,
                "-o", responseBody, "-w", "%{http_code}",
                "-X", "POST",
                "--data-urlencode", $"__RequestVerificationToken={WebUtility.HtmlDecode(tokenMatch.Groups[1].Value)}",
                "--data-urlencode", "Input.Email=manager@example.test",
                "--data-urlencode", "Input.Password=fake-test-only",
                $"{host.Address}/Account/Login");

            Assert.Contains(postStatus.Trim(), new[] { "302", "303" });
            var headers = await File.ReadAllTextAsync(responseHeaders);
            var location = Regex.Match(headers, @"(?im)^Location:\s*(\S+)");
            Assert.True(location.Success, "The successful login response did not include a redirect.");
            var redirectUri = new Uri(new Uri(host.Address), location.Groups[1].Value);
            Assert.Equal("/manager", redirectUri.AbsolutePath);
            var authCookie = headers.Split("\r\n", StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault(line => line.StartsWith("Set-Cookie: .AspNetCore.Identity.Application=", StringComparison.OrdinalIgnoreCase));
            Assert.NotNull(authCookie);
            Assert.Contains("path=/", authCookie, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("samesite=lax", authCookie, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("secure", authCookie, StringComparison.OrdinalIgnoreCase);

            var protectedStatus = await RunCurlAsync(
                "-sS", "-b", cookieJar, "-o", responseBody, "-w", "%{http_code}",
                $"{host.Address}/manager");
            var protectedResponse = await File.ReadAllTextAsync(responseBody);
            Assert.Equal("200", protectedStatus.Trim());
            Assert.Contains("Operations overview", protectedResponse);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static async Task<string> RunCurlAsync(params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("curl.exe")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Could not start curl.exe for the login HTTP test.");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var output = await outputTask;
        var error = await errorTask;
        Assert.True(process.ExitCode == 0, $"curl.exe failed with exit code {process.ExitCode}: {error}");
        return output;
    }

    private sealed class LoginTestHost : IAsyncDisposable
    {
        private readonly WebApplication app;

        private LoginTestHost(WebApplication app, string address)
        {
            this.app = app;
            Address = address;
        }

        public string Address { get; }

        public static async Task<LoginTestHost> StartAsync()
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
                .AddIdentityCore<ApplicationUser>()
                .AddSignInManager();
            builder.Services.AddSingleton<IUserStore<ApplicationUser>, FakeUserStore>();
            builder.Services.AddScoped<UserManager<ApplicationUser>, FakeUserManager>();
            builder.Services.AddScoped<SignInManager<ApplicationUser>, FakeSignInManager>();
            builder.Services.AddCascadingAuthenticationState();
            builder.Services.AddAuthorization();
            builder.Services.AddLocalization();
            builder.Services.Configure<Microsoft.AspNetCore.Builder.RequestLocalizationOptions>(options =>
            {
                var english = new System.Globalization.CultureInfo("en");
                options.DefaultRequestCulture = new Microsoft.AspNetCore.Localization.RequestCulture(english);
                options.SupportedCultures = [english];
                options.SupportedUICultures = [english];
            });
            builder.Services.AddRazorPages();
            builder.Services
                .AddAuthentication(options => options.DefaultScheme = IdentityConstants.ApplicationScheme)
                .AddIdentityCookies();
            builder.Services.ConfigureApplicationCookie(options =>
            {
                options.Cookie.Path = "/";
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
                    ? CookieSecurePolicy.SameAsRequest
                    : CookieSecurePolicy.Always;
            });
            builder.Services.AddRazorComponents().AddInteractiveServerComponents();
            builder.Services.AddSingleton(TimeProvider.System);
            builder.Services.AddScoped<LiveMapInterop>();
            builder.Services.AddScoped<DriverLocationInterop>();
            builder.Services.AddSingleton<IManagerDashboardService, EmptyManagerDashboardService>();
            builder.Services.AddSingleton<ILocationBroadcaster, EmptyLocationBroadcaster>();

            var app = builder.Build();
            app.UseStaticFiles();
            app.UseRequestLocalization();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseAntiforgery();
            app.MapGet("/_framework/blazor.web.js", () =>
                Results.Content(string.Empty, "text/javascript"));
            app.MapRazorPages();
            app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
            await app.StartAsync();

            var address = app.Services.GetRequiredService<IServer>().Features
                .Get<IServerAddressesFeature>()!.Addresses.Single();
            return new LoginTestHost(app, address);
        }

        public ValueTask DisposeAsync() => app.DisposeAsync();

        private static string FindRepositoryRoot()
        {
            var current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current is not null && !File.Exists(Path.Combine(current.FullName, "DriverTime.sln")))
            {
                current = current.Parent;
            }

            return current?.FullName
                ?? throw new DirectoryNotFoundException("Could not locate DriverTime.sln for the login HTTP test.");
        }
    }

    private sealed class FakeSignInManager(
        UserManager<ApplicationUser> userManager,
        IHttpContextAccessor contextAccessor,
        IUserClaimsPrincipalFactory<ApplicationUser> claimsFactory,
        IOptions<IdentityOptions> options,
        ILogger<SignInManager<ApplicationUser>> logger,
        IAuthenticationSchemeProvider schemes,
        IUserConfirmation<ApplicationUser> confirmation)
        : SignInManager<ApplicationUser>(
            userManager, contextAccessor, claimsFactory, options, logger, schemes, confirmation)
    {
        public override async Task<SignInResult> PasswordSignInAsync(
            string userName,
            string password,
            bool isPersistent,
            bool lockoutOnFailure)
        {
            var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, "fake-manager"),
                new Claim(ClaimTypes.Name, "manager@example.test"),
                new Claim(ClaimTypes.Email, "manager@example.test"),
                new Claim(ClaimTypes.Role, AppRoles.Manager)
            ],
            IdentityConstants.ApplicationScheme));
            await Context!.SignInAsync(IdentityConstants.ApplicationScheme, principal);
            return SignInResult.Success;
        }

        public override Task SignOutAsync() =>
            Context!.SignOutAsync(IdentityConstants.ApplicationScheme);
    }

    private sealed class FakeUserManager(
        IUserStore<ApplicationUser> store,
        IOptions<IdentityOptions> options,
        IPasswordHasher<ApplicationUser> passwordHasher,
        IEnumerable<IUserValidator<ApplicationUser>> userValidators,
        IEnumerable<IPasswordValidator<ApplicationUser>> passwordValidators,
        ILookupNormalizer keyNormalizer,
        IdentityErrorDescriber errors,
        IServiceProvider services,
        ILogger<UserManager<ApplicationUser>> logger)
        : UserManager<ApplicationUser>(
            store, options, passwordHasher, userValidators, passwordValidators,
            keyNormalizer, errors, services, logger)
    {
        private static readonly ApplicationUser ManagerUser = new()
        {
            Id = "fake-manager",
            UserName = "manager@example.test",
            Email = "manager@example.test"
        };

        public override Task<ApplicationUser?> FindByEmailAsync(string email) =>
            Task.FromResult<ApplicationUser?>(string.Equals(
                email, ManagerUser.Email, StringComparison.OrdinalIgnoreCase) ? ManagerUser : null);

        public override Task<bool> IsInRoleAsync(ApplicationUser user, string roleName) =>
            Task.FromResult(roleName == AppRoles.Manager);
    }

    private sealed class FakeUserStore : IUserStore<ApplicationUser>
    {
        public Task<IdentityResult> CreateAsync(ApplicationUser user, CancellationToken cancellationToken) =>
            Task.FromResult(IdentityResult.Success);

        public Task<IdentityResult> UpdateAsync(ApplicationUser user, CancellationToken cancellationToken) =>
            Task.FromResult(IdentityResult.Success);

        public Task<IdentityResult> DeleteAsync(ApplicationUser user, CancellationToken cancellationToken) =>
            Task.FromResult(IdentityResult.Success);

        public Task<ApplicationUser?> FindByIdAsync(string userId, CancellationToken cancellationToken) =>
            Task.FromResult<ApplicationUser?>(null);

        public Task<ApplicationUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken) =>
            Task.FromResult<ApplicationUser?>(null);

        public Task<string?> GetNormalizedUserNameAsync(ApplicationUser user, CancellationToken cancellationToken) =>
            Task.FromResult<string?>(user.NormalizedUserName);

        public Task<string> GetUserIdAsync(ApplicationUser user, CancellationToken cancellationToken) =>
            Task.FromResult(user.Id);

        public Task<string?> GetUserNameAsync(ApplicationUser user, CancellationToken cancellationToken) =>
            Task.FromResult<string?>(user.UserName);

        public Task SetNormalizedUserNameAsync(ApplicationUser user, string? normalizedName, CancellationToken cancellationToken)
        {
            user.NormalizedUserName = normalizedName;
            return Task.CompletedTask;
        }

        public Task SetUserNameAsync(ApplicationUser user, string? userName, CancellationToken cancellationToken)
        {
            user.UserName = userName;
            return Task.CompletedTask;
        }

        public void Dispose()
        {
        }
    }

    private sealed class EmptyManagerDashboardService : IManagerDashboardService
    {
        public Task<ManagerDashboardSnapshotDto> GetLiveSnapshotAsync(CancellationToken cancellationToken = default) =>
            Task.FromException<ManagerDashboardSnapshotDto>(
                new KeyNotFoundException("Test dashboard snapshot is intentionally unavailable."));
    }

    private sealed class EmptyLocationBroadcaster : ILocationBroadcaster
    {
        public Task Publish(Guid restaurantId, DriverLocationUpdateDto update) => Task.CompletedTask;
        public Task PublishAlert(Guid restaurantId, DeliveryEtaAlert alert) => Task.CompletedTask;
        public IDisposable Subscribe(Guid restaurantId, Func<DriverLocationUpdateDto, Task> handler) => EmptySubscription.Instance;
        public IDisposable SubscribeAlerts(Guid restaurantId, Func<DeliveryEtaAlert, Task> handler) => EmptySubscription.Instance;

        private sealed class EmptySubscription : IDisposable
        {
            public static readonly EmptySubscription Instance = new();
            public void Dispose() { }
        }
    }
}
