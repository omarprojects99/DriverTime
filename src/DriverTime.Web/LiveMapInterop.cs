using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using DriverTime.Application;

namespace DriverTime.Web;

public sealed record LiveMapLabels(
    string Restaurant,
    string Returning,
    string OnDelivery,
    string Destination,
    string TileLoadError);

public sealed class LiveMapInterop(IJSRuntime jsRuntime) : IAsyncDisposable
{
    private IJSObjectReference? _module;
    private DotNetObjectReference<LiveMapInterop>? _dotNetReference;
    private Func<bool, Task>? _connectionStateChanged;
    private Func<string, Task>? _mapErrorChanged;

    public async Task InitializeAsync(
        ElementReference mapElement,
        double latitude,
        double longitude,
        Func<bool, Task> connectionStateChanged,
        Func<string, Task> mapErrorChanged,
        LiveMapLabels labels,
        CancellationToken cancellationToken = default)
    {
        _connectionStateChanged = connectionStateChanged;
        _mapErrorChanged = mapErrorChanged;
        _dotNetReference = DotNetObjectReference.Create(this);
        var module = await GetModuleAsync(cancellationToken);
        await module.InvokeVoidAsync(
            "initializeMap",
            cancellationToken,
            mapElement,
            latitude,
            longitude,
            _dotNetReference,
            labels);
    }

    public async Task UpdateDriverAsync(
        ManagerLiveDriverDto driver,
        CancellationToken cancellationToken = default)
    {
        var module = await GetModuleAsync(cancellationToken);
        await module.InvokeVoidAsync("updateDriver", cancellationToken, driver);
    }

    public async Task RemoveDriverAsync(
        Guid driverId,
        CancellationToken cancellationToken = default)
    {
        var module = await GetModuleAsync(cancellationToken);
        await module.InvokeVoidAsync("removeDriver", cancellationToken, driverId);
    }

    public async Task FocusDriverAsync(
        Guid driverId,
        CancellationToken cancellationToken = default)
    {
        var module = await GetModuleAsync(cancellationToken);
        await module.InvokeVoidAsync("focusDriver", cancellationToken, driverId);
    }

    public async Task FitInitialBoundsAsync(CancellationToken cancellationToken = default)
    {
        var module = await GetModuleAsync(cancellationToken);
        await module.InvokeVoidAsync("fitInitialBounds", cancellationToken);
    }

    [JSInvokable]
    public Task ConnectionStateChangedAsync(bool connected) =>
        _connectionStateChanged?.Invoke(connected) ?? Task.CompletedTask;

    [JSInvokable]
    public Task MapErrorChangedAsync(string message) =>
        _mapErrorChanged?.Invoke(message) ?? Task.CompletedTask;

    public Task LogInitializationFailureAsync(string message) =>
        jsRuntime.InvokeVoidAsync("console.error", "Live map initialization failed.", message).AsTask();

    public async ValueTask DisposeAsync()
    {
        if (_module is not null)
        {
            try
            {
                await _module.InvokeVoidAsync("disposeMap");
                await _module.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
            }

            _module = null;
        }

        _dotNetReference?.Dispose();
        _dotNetReference = null;
        _connectionStateChanged = null;
        _mapErrorChanged = null;
    }

    private async Task<IJSObjectReference> GetModuleAsync(CancellationToken cancellationToken)
    {
        _module ??= await jsRuntime.InvokeAsync<IJSObjectReference>(
            "import",
            cancellationToken,
            "./js/livemap.js");
        return _module;
    }
}
