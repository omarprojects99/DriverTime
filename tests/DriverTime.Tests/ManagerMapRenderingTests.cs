using System.Security.Claims;
using System.Net;
using System.Text.Json;
using System.Text.Encodings.Web;
using DriverTime.Application;
using DriverTime.Domain;
using DriverTime.Web;
using DriverTime.Web.Components;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;
using Xunit;
using Xunit.Sdk;

namespace DriverTime.Tests;

public sealed class ManagerMapRenderingTests
{
    [Fact]
    public async Task ManagerMapInitializesWithEmptyAndPopulatedSnapshotsAndSurvivesRefresh()
    {
        await using var host = await TestManagerHost.StartAsync();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Channel = "chrome",
            Headless = true
        });
        var page = await browser.NewPageAsync();
        var consoleMessages = new List<string>();
        page.Response += (_, response) =>
        {
            if (response.Status >= 400)
            {
                consoleMessages.Add($"HTTP {response.Status}: {response.Url}");
            }
        };
        page.RequestFailed += (_, request) => consoleMessages.Add($"Request failed: {request.Url} ({request.Failure})");
        page.Console += (_, message) => consoleMessages.Add($"{message.Type}: {message.Text}");
        page.PageError += (_, error) => consoleMessages.Add($"pageerror: {error}");

        host.Dashboard.DelayNextInteractiveSnapshot();
        await page.GotoAsync($"{host.Address}/manager", new PageGotoOptions
        {
            WaitUntil = WaitUntilState.DOMContentLoaded
        });
        await page.Locator("#manager-live-map").WaitForAsync(new LocatorWaitForOptions
        {
            State = WaitForSelectorState.Visible,
            Timeout = 15000
        });
        Assert.Equal(0, await page.Locator(".leaflet-container").CountAsync());
        Assert.Equal("Map: starting", await page.Locator(".map-status").InnerTextAsync());
        await host.Dashboard.WaitForDelayedSnapshotRequestAsync();
        host.Dashboard.CompleteDelayedSnapshot();
        await AssertMapReadyAsync(page, consoleMessages);
        Assert.Equal(1, await page.Locator(".leaflet-marker-icon").CountAsync());
        Assert.Contains("No drivers are currently", await page.Locator(".live-driver-list").InnerTextAsync());

        host.Dashboard.SetSnapshot(CreateSnapshot([CreateDriver(hasLocation: false)]));
        await page.ReloadAsync();
        await AssertMapReadyAsync(page, consoleMessages);
        Assert.Contains("Waiting for the first GPS point", await page.Locator(".live-driver-card").InnerTextAsync());
        Assert.Equal(2, await page.Locator(".leaflet-marker-icon").CountAsync());

        host.Dashboard.SetSnapshot(CreateSnapshot([CreateDriver(hasLocation: true)]));
        await page.ReloadAsync();
        await AssertMapReadyAsync(page, consoleMessages);
        Assert.Equal(1, await page.Locator(".driver-map-icon").CountAsync());
        Assert.Equal(3, await page.Locator(".leaflet-marker-icon").CountAsync());

        await page.EvaluateAsync(
            "() => document.getElementById('components-reconnect-modal').classList.add('components-reconnect-show')");
        await page.Locator(".live-connection.disconnected").WaitForAsync(new LocatorWaitForOptions { Timeout = 5000 });
        await page.EvaluateAsync(
            "() => document.getElementById('components-reconnect-modal').classList.remove('components-reconnect-show')");
        await page.GetByText("Map: ready", new PageGetByTextOptions { Exact = true })
            .WaitForAsync(new LocatorWaitForOptions { Timeout = 15000 });
        Assert.True(await page.Locator("#manager-live-map.leaflet-container").CountAsync() > 0);

        host.Dashboard.SetSnapshot(CreateSnapshot(
            [CreateDriver(hasLocation: true, name: "Refreshed Driver")],
            "Refreshed Restaurant"));
        await page.ReloadAsync();
        await AssertMapReadyAsync(page, consoleMessages);
        Assert.Contains("Refreshed Restaurant", await page.Locator(".restaurant-map-label").InnerTextAsync());
        Assert.Contains("Refreshed Driver", await page.Locator(".live-driver-card").InnerTextAsync());
        Assert.Equal(1, await page.Locator(".driver-map-icon").CountAsync());
        Assert.Equal(3, await page.Locator(".leaflet-marker-icon").CountAsync());
    }

    [Fact]
    public async Task AuthenticatedPagesRenderAtResponsiveSizesAndThemes()
    {
        await using var host = await TestManagerHost.StartAsync();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Channel = "chrome",
            Headless = true
        });
        var page = await browser.NewPageAsync();
        var consoleErrors = new List<string>();
        page.Console += (_, message) =>
        {
            if (message.Type == "error")
            {
                consoleErrors.Add(message.Text);
            }
        };
        page.PageError += (_, error) => consoleErrors.Add(error);

        var screenshotsDirectory = Path.Combine(Path.GetTempPath(), "DriverTime-ui-review");
        Directory.CreateDirectory(screenshotsDirectory);
        var routes = new[]
        {
            ("manager", "/manager"),
            ("drivers", "/manager/drivers"),
            ("orders", "/manager/orders"),
            ("settings", "/manager/settings"),
            ("driver", "/driver")
        };

        foreach (var (pageName, route) in routes)
        {
            foreach (var width in new[] { 390, 1280 })
            {
                foreach (var theme in new[] { "light", "dark" })
                {
                    await page.SetViewportSizeAsync(width, 900);
                    await page.GotoAsync($"{host.Address}{route}", new PageGotoOptions
                    {
                        WaitUntil = WaitUntilState.DOMContentLoaded
                    });
                    await page.Locator(".app-shell[data-ui-ready='true']").WaitForAsync(
                        new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
                    var themeSelector = width <= 900
                        ? page.Locator(".mobile-theme-select")
                        : page.Locator(".theme-control select");
                    await themeSelector.SelectOptionAsync(theme);
                    var appliedTheme = await page.EvaluateAsync<string?>(
                        "() => document.documentElement.getAttribute('data-theme')");
                    Assert.Equal(theme, appliedTheme);
                    await page.Locator("main").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });

                    if (pageName == "manager")
                    {
                        await AssertMapReadyAsync(page, consoleErrors);
                    }

                    await page.ScreenshotAsync(new PageScreenshotOptions
                    {
                        Path = Path.Combine(screenshotsDirectory, $"{pageName}-{width}-{theme}.png"),
                        FullPage = true
                    });

                    foreach (var responsiveWidth in new[] { 360, 768, 1024, 1440 })
                    {
                        await page.SetViewportSizeAsync(responsiveWidth, 900);
                        var hasHorizontalOverflow = await page.EvaluateAsync<bool>(
                            "() => document.documentElement.scrollWidth > document.documentElement.clientWidth");
                        Assert.False(
                            hasHorizontalOverflow,
                            $"{pageName} has horizontal overflow at {responsiveWidth}px in {theme} theme.");
                    }
                }
            }
        }

        await page.SetViewportSizeAsync(390, 900);
        await page.GotoAsync($"{host.Address}/manager/orders", new PageGotoOptions
        {
            WaitUntil = WaitUntilState.DOMContentLoaded
        });
        await page.Locator(".app-shell[data-ui-ready='true']").WaitForAsync(
            new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        var addressInput = page.Locator("#order-address");
        await addressInput.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await addressInput.FillAsync("Sample");
        Assert.Equal("Sample", await host.Manager.WaitForSuggestionsRequestAsync());
        var suggestion = page.Locator("#address-suggestions .address-suggestion");
        await suggestion.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await addressInput.PressAsync("ArrowDown");
        await addressInput.PressAsync("Enter");
        Assert.Equal("12 Sample Street, Dortmund", await addressInput.InputValueAsync());
        Assert.Contains("Location found", await page.Locator("#order-form").InnerTextAsync());

        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Cancel order" }).ClickAsync();
        var confirmation = page.Locator("[role='alertdialog']");
        await confirmation.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        Assert.True(await confirmation.EvaluateAsync<bool>("element => document.activeElement === element"));
        await confirmation.PressAsync("Escape");
        await confirmation.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Detached });

        Assert.Empty(consoleErrors);
        Console.WriteLine($"UI screenshots saved to: {screenshotsDirectory}");
    }

    private static async Task AssertMapReadyAsync(IPage page, IReadOnlyCollection<string> consoleMessages)
    {
        try
        {
            await page.Locator("#manager-live-map.leaflet-container").WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Visible,
                Timeout = 15000
            });
            await page.GetByText("Map: ready", new PageGetByTextOptions { Exact = true })
                .WaitForAsync(new LocatorWaitForOptions { Timeout = 15000 });
            Assert.True(await page.Locator(".leaflet-container").CountAsync() > 0);
        }
        catch (TimeoutException exception)
        {
            var body = await page.Locator("body").InnerTextAsync();
            using var client = new HttpClient();
            using var frameworkResponse = await client.GetAsync(new Uri(new Uri(page.Url), "/_framework/blazor.web.js"));
            var frameworkBody = await frameworkResponse.Content.ReadAsStringAsync();
            throw new XunitException(
                $"Manager map did not initialize at {page.Url}. Body: {body}. Browser messages: {string.Join(" | ", consoleMessages)}. Framework response: {(int)frameworkResponse.StatusCode} {frameworkBody}. {exception.Message}");
        }
    }

    private static ManagerDashboardSnapshotDto CreateSnapshot(
        ManagerLiveDriverDto[]? drivers = null,
        string restaurantName = "Test Restaurant") =>
        new(
            TestManagerHost.RestaurantId,
            new ManagerRestaurantDto(TestManagerHost.RestaurantId, restaurantName, 51.5136, 7.4653),
            drivers ?? []);

    private static ManagerLiveDriverDto CreateDriver(bool hasLocation, string name = "Test Driver")
    {
        var timestamp = hasLocation ? DateTimeOffset.UtcNow : (DateTimeOffset?)null;
        return new ManagerLiveDriverDto(
            Guid.Parse("64b748a4-6a1e-4e31-bd8a-f76bb1f14ae8"),
            Guid.Parse("521f1559-54c5-4afe-a8d3-e2f35e10e53e"),
            name,
            DriverStatus.OnDelivery,
            "Test delivery address",
            51.5050,
            7.4800,
            hasLocation ? 51.5200 : null,
            hasLocation ? 7.4700 : null,
            timestamp,
            hasLocation ? DriverSignalState.Live : DriverSignalState.NoSignal);
    }

    private sealed class TestManagerHost : IAsyncDisposable
    {
        public static readonly Guid RestaurantId = Guid.Parse("ad00b1e2-3018-4914-8510-7a8a15bf3f34");
        private readonly WebApplication _app;

        private TestManagerHost(
            WebApplication app,
            string address,
            FakeManagerDashboardService dashboard,
            FakeManagerService manager)
        {
            _app = app;
            Address = address;
            Dashboard = dashboard;
            Manager = manager;
        }

        public string Address { get; }
        public FakeManagerDashboardService Dashboard { get; }
        public FakeManagerService Manager { get; }

        public static async Task<TestManagerHost> StartAsync()
        {
            var repositoryRoot = FindRepositoryRoot();
            var webRoot = Path.Combine(repositoryRoot, "src", "DriverTime.Web", "wwwroot");
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ApplicationName = typeof(App).Assembly.FullName,
                ContentRootPath = repositoryRoot,
                WebRootPath = webRoot,
                EnvironmentName = Environments.Development
            });
            builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
            builder.Services
                .AddAuthentication(TestManagerAuthenticationHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestManagerAuthenticationHandler>(
                    TestManagerAuthenticationHandler.SchemeName,
                    _ => { });
            builder.Services.AddAuthorization();
            builder.Services.AddLocalization();
            builder.Services.Configure<Microsoft.AspNetCore.Builder.RequestLocalizationOptions>(options =>
            {
                var english = new System.Globalization.CultureInfo("en");
                options.DefaultRequestCulture = new Microsoft.AspNetCore.Localization.RequestCulture(english);
                options.SupportedCultures = [english];
                options.SupportedUICultures = [english];
            });
            builder.Services.AddCascadingAuthenticationState();
            builder.Services.AddRazorComponents().AddInteractiveServerComponents();
            builder.Services.AddSingleton(TimeProvider.System);
            builder.Services.AddScoped<LiveMapInterop>();
            builder.Services.AddScoped<DriverLocationInterop>();

            builder.Services.AddSingleton<FakeManagerDashboardService>();
            builder.Services.AddSingleton<IManagerDashboardService>(
                services => services.GetRequiredService<FakeManagerDashboardService>());
            var geocoding = new FakeGeocodingService();
            var manager = new FakeManagerService(geocoding);
            builder.Services.AddSingleton<IManagerService>(manager);
            builder.Services.AddSingleton<IDriverService, FakeDriverService>();
            builder.Services.AddSingleton<ILocationBroadcaster, EmptyLocationBroadcaster>();

            var app = builder.Build();
            app.UseStaticFiles();
            app.UseRequestLocalization();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseAntiforgery();
            app.MapGet("/_framework/blazor.web.js", () =>
                Results.File(FindBlazorWebScript(), "text/javascript"));
            app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
            await app.StartAsync();

            var dashboard = app.Services.GetRequiredService<FakeManagerDashboardService>();
            var addresses = app.Services.GetRequiredService<IServer>().Features
                .Get<IServerAddressesFeature>()!;
            var address = addresses.Addresses.Single();
            return new TestManagerHost(app, address, dashboard, manager);
        }

        public async ValueTask DisposeAsync() => await _app.DisposeAsync();

        private static string FindRepositoryRoot()
        {
            var current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current is not null && !File.Exists(Path.Combine(current.FullName, "DriverTime.sln")))
            {
                current = current.Parent;
            }

            return current?.FullName
                ?? throw new DirectoryNotFoundException("Could not locate DriverTime.sln for the map browser test.");
        }

        private static string FindBlazorWebScript()
        {
            var manifestPath = Path.Combine(
                AppContext.BaseDirectory,
                $"{typeof(App).Assembly.GetName().Name}.staticwebassets.runtime.json");
            using var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
            var frameworkRoot = manifest.RootElement
                .GetProperty("ContentRoots")
                .EnumerateArray()
                .Select(root => root.GetString())
                .First(root => root is not null &&
                    root.Contains("microsoft.aspnetcore.app.internal.assets", StringComparison.OrdinalIgnoreCase) &&
                    Path.GetFileName(Path.TrimEndingDirectorySeparator(root)) == "_framework");
            var scriptPath = Path.Combine(frameworkRoot!, "blazor.web.js");
            return File.Exists(scriptPath)
                ? scriptPath
                : throw new FileNotFoundException("Blazor's browser runtime was not found in the app static assets.", scriptPath);
        }
    }

    private sealed class FakeManagerDashboardService : IManagerDashboardService
    {
        private ManagerDashboardSnapshotDto _snapshot = CreateSnapshot();
        private TaskCompletionSource<ManagerDashboardSnapshotDto>? _nextSnapshot;
        private TaskCompletionSource<ManagerDashboardSnapshotDto>? _pendingSnapshot;
        private TaskCompletionSource? _snapshotRequest;
        private int _callCount;

        public void SetSnapshot(ManagerDashboardSnapshotDto snapshot) =>
            Volatile.Write(ref _snapshot, snapshot);

        public void DelayNextInteractiveSnapshot()
        {
            Interlocked.Exchange(
                ref _nextSnapshot,
                new TaskCompletionSource<ManagerDashboardSnapshotDto>(TaskCreationOptions.RunContinuationsAsynchronously));
            Interlocked.Exchange(
                ref _snapshotRequest,
                new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        }

        public async Task WaitForDelayedSnapshotRequestAsync()
        {
            var request = Volatile.Read(ref _snapshotRequest)
                ?? throw new InvalidOperationException("No delayed snapshot was configured.");
            try
            {
                await request.Task.WaitAsync(TimeSpan.FromSeconds(15));
            }
            catch (TimeoutException exception)
            {
                throw new InvalidOperationException(
                    $"The delayed snapshot was not requested. Snapshot calls: {Volatile.Read(ref _callCount)}.",
                    exception);
            }
        }

        public void CompleteDelayedSnapshot()
        {
            var pending = Volatile.Read(ref _pendingSnapshot)
                ?? throw new InvalidOperationException("The delayed dashboard snapshot has not started.");
            pending.TrySetResult(Volatile.Read(ref _snapshot));
            Interlocked.CompareExchange(ref _pendingSnapshot, null, pending);
        }

        public Task<ManagerDashboardSnapshotDto> GetLiveSnapshotAsync(CancellationToken cancellationToken = default)
        {
            var callNumber = Interlocked.Increment(ref _callCount);
            var delayed = callNumber >= 2 ? Interlocked.Exchange(ref _nextSnapshot, null) : null;
            if (delayed is null)
            {
                return Task.FromResult(Volatile.Read(ref _snapshot));
            }

            Volatile.Write(ref _pendingSnapshot, delayed);
            Volatile.Read(ref _snapshotRequest)?.TrySetResult();
            return delayed.Task.WaitAsync(cancellationToken);
        }

    }

    private sealed class EmptyLocationBroadcaster : ILocationBroadcaster
    {
        public Task Publish(Guid restaurantId, DriverLocationUpdateDto update) => Task.CompletedTask;

        public Task PublishAlert(Guid restaurantId, DeliveryEtaAlert alert) => Task.CompletedTask;

        public IDisposable Subscribe(Guid restaurantId, Func<DriverLocationUpdateDto, Task> handler) =>
            EmptySubscription.Instance;

        public IDisposable SubscribeAlerts(Guid restaurantId, Func<DeliveryEtaAlert, Task> handler) =>
            EmptySubscription.Instance;

        private sealed class EmptySubscription : IDisposable
        {
            public static EmptySubscription Instance { get; } = new();
            public void Dispose() { }
        }
    }

    private sealed class FakeManagerService(FakeGeocodingService geocoding) : IManagerService
        {
            private readonly TaskCompletionSource<string> suggestionsRequestCompleted =
                new(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task<string> WaitForSuggestionsRequestAsync() =>
                suggestionsRequestCompleted.Task.WaitAsync(TimeSpan.FromSeconds(15));

            private static readonly Guid DriverId = Guid.Parse("da205058-7a1a-43bc-a9a8-cce8f19a87ec");
            private static readonly Guid OrderId = Guid.Parse("4ceab738-aebf-458f-8b48-7e78f160fa4b");

            public Task<IReadOnlyList<ManagerDriverDto>> GetDriversAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<ManagerDriverDto>>(
                    [new ManagerDriverDto(DriverId, "Avery Driver", "avery@example.invalid", DriverStatus.AtRestaurant, true)]);

            public Task<ManagerDriverDto> CreateDriverAsync(
                CreateDriverRequest request,
                CancellationToken cancellationToken = default) =>
                Task.FromResult(new ManagerDriverDto(DriverId, request.Name, request.Email, DriverStatus.AtRestaurant, true));

            public Task UpdateDriverNameAsync(Guid driverId, string name, CancellationToken cancellationToken = default) =>
                Task.CompletedTask;

            public Task SetDriverActiveAsync(Guid driverId, bool isActive, CancellationToken cancellationToken = default) =>
                Task.CompletedTask;

            public Task<IReadOnlyList<ManagerOrderDto>> GetTodayOrdersAsync(
                OrderStatus? status = null,
                CancellationToken cancellationToken = default)
            {
                IReadOnlyList<ManagerOrderDto> orders =
                [
                    new ManagerOrderDto(
                        OrderId,
                        "12 Sample Street, Dortmund",
                        51.5200,
                        7.4700,
                        "Ring the bell",
                        DateTimeOffset.UtcNow,
                        null,
                        OrderStatus.New,
                        DriverId,
                        "Avery Driver",
                        true)
                ];
                return Task.FromResult<IReadOnlyList<ManagerOrderDto>>(
                    status is null ? orders : orders.Where(order => order.Status == status).ToArray());
            }

            public Task<IReadOnlyList<ActiveDriverOption>> GetActiveDriversAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<ActiveDriverOption>>([new ActiveDriverOption(DriverId, "Avery Driver")]);

            public async Task<AddressSuggestionsResult> GetAddressSuggestionsAsync(
                string address,
                CancellationToken cancellationToken = default)
            {
                var result = await geocoding.GetSuggestionsAsync(address, "DE", null, cancellationToken);
                suggestionsRequestCompleted.TrySetResult(address);
                return result;
            }

            public Task<OrderLocationResult> CreateOrderAsync(
                CreateOrderRequest request,
                CancellationToken cancellationToken = default) =>
                Task.FromResult(new OrderLocationResult(OrderId, true));

            public Task<OrderLocationResult> UpdateOrderAsync(
                Guid orderId,
                UpdateOrderRequest request,
                CancellationToken cancellationToken = default) =>
                Task.FromResult(new OrderLocationResult(orderId, true));

            public Task AssignOrderDriverAsync(
                Guid orderId,
                Guid? driverId,
                CancellationToken cancellationToken = default) => Task.CompletedTask;

            public Task CancelOrderAsync(Guid orderId, CancellationToken cancellationToken = default) => Task.CompletedTask;

            public Task<RestaurantSettingsDto> GetRestaurantSettingsAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult(new RestaurantSettingsDto("Sample Restaurant", 51.5136, 7.4653, 8));

            public Task UpdateRestaurantSettingsAsync(
                UpdateRestaurantSettingsRequest request,
                CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeGeocodingService : IGeocodingService
    {
        public Task<AddressSuggestionsResult> GetSuggestionsAsync(
            string address,
            string countryCode,
            GeoCoordinate? focus,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new AddressSuggestionsResult(
                [new AddressSuggestion("12 Sample Street, Dortmund", 51.5200, 7.4700)],
                null));

        public Task<GeocodingResult> GeocodeAsync(
            string address,
            string countryCode,
            GeoCoordinate? focus,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new GeocodingResult(null, OpenRouteServiceFailureCategory.NotFound));
    }

    private sealed class FakeDriverService : IDriverService
        {
            private static readonly Guid OrderId = Guid.Parse("4ceab738-aebf-458f-8b48-7e78f160fa4b");

            public Task<DriverDashboardDto> GetDashboardAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult(new DriverDashboardDto(
                    [new DriverOrderDto(OrderId, "12 Sample Street, Dortmund", "Ring the bell", OrderStatus.New)],
                    null));

            public Task StartDeliveryAsync(Guid orderId, CancellationToken cancellationToken = default) => Task.CompletedTask;

            public Task MarkDeliveredAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

            public Task MarkReturnedAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

            public Task CancelDeliveryAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

            public Task RecordLocationAsync(
                double latitude,
                double longitude,
                DateTimeOffset timestampUtc,
                CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class TestManagerAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "TestManager";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, "manager-map-test"),
                new Claim(ClaimTypes.Name, "manager-map-test@example.invalid"),
                new Claim(ClaimTypes.Role, AppRoles.Manager),
                new Claim(ClaimTypes.Role, AppRoles.Driver)
            ],
            Scheme.Name);
            var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }
}
