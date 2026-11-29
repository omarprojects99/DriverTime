using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace DriverTime.Web;

public sealed record BrowserLocation(double Latitude, double Longitude, DateTimeOffset TimestampUtc);

public sealed class DriverLocationInterop(IJSRuntime jsRuntime) : IAsyncDisposable
{
    private IJSObjectReference? _module;
    private DotNetObjectReference<DriverLocationInterop>? _dotNetReference;
    private Func<BrowserLocation, Task>? _onLocation;
    private Func<string, Task>? _onError;

    public async Task<bool> StartAsync(
        Func<BrowserLocation, Task> onLocation,
        Func<string, Task> onError,
        CancellationToken cancellationToken = default)
    {
        await StopAsync();
        _onLocation = onLocation;
        _onError = onError;
        _dotNetReference = DotNetObjectReference.Create(this);
        var module = await GetModuleAsync(cancellationToken);
        return await module.InvokeAsync<bool>("startWatch", cancellationToken, _dotNetReference);
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        if (_module is not null)
        {
            try
            {
                await _module.InvokeVoidAsync("stopWatch", cancellationToken);
            }
            catch (JSDisconnectedException)
            {
            }
        }

        _dotNetReference?.Dispose();
        _dotNetReference = null;
        _onLocation = null;
        _onError = null;
    }

    public async Task StopAndSubmitAsync(
        ElementReference form,
        CancellationToken cancellationToken = default)
    {
        var module = await GetModuleAsync(cancellationToken);
        await module.InvokeVoidAsync("stopAndSubmit", cancellationToken, form);
        _dotNetReference?.Dispose();
        _dotNetReference = null;
        _onLocation = null;
        _onError = null;
    }

    [JSInvokable]
    public Task ReceivePositionAsync(
        double latitude,
        double longitude,
        long timestampUnixMilliseconds)
    {
        var location = new BrowserLocation(
            latitude,
            longitude,
            DateTimeOffset.FromUnixTimeMilliseconds(timestampUnixMilliseconds));
        return _onLocation?.Invoke(location) ?? Task.CompletedTask;
    }

    [JSInvokable]
    public Task ReceiveErrorAsync(string code) =>
        _onError?.Invoke(code) ?? Task.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        if (_module is not null)
        {
            try
            {
                await _module.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
            }

            _module = null;
        }
    }

    private async Task<IJSObjectReference> GetModuleAsync(CancellationToken cancellationToken)
    {
        _module ??= await jsRuntime.InvokeAsync<IJSObjectReference>(
            "import",
            cancellationToken,
            "./js/geolocation.js");
        return _module;
    }
}
