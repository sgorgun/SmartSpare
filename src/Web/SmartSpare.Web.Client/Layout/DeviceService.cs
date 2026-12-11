using Microsoft.JSInterop;

namespace SmartSpare.Web.Client.Layout;

/// <summary>
/// Device detection (#604): reads the screen through <c>wwwroot/js/device.js</c> once the layout is interactive, keeps the
/// current <see cref="DeviceProfile"/>, writes it onto &lt;html&gt; as data attributes and tells the layout when it
/// changes (a turn, a resize). Until then <see cref="Current"/> is null and the layout shows nothing device-specific.
/// JavaScript errors never reach the UI.
/// </summary>
public sealed class DeviceService(IJSRuntime js) : IAsyncDisposable
{
    private IJSObjectReference? _module;
    private DotNetObjectReference<DeviceService>? _self;

    public DeviceProfile? Current { get; private set; }

    public event Action? Changed;

    public async Task StartAsync()
    {
        try
        {
            _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./js/device.js");
            _self ??= DotNetObjectReference.Create(this);
            await ApplyAsync(await _module.InvokeAsync<DeviceReading>("start", _self));
        }
        catch (JSException)
        {
            // No detection: the layout keeps its breakpoints and shows nothing device-specific.
        }
    }

    [JSInvokable]
    public Task OnDeviceChanged(DeviceReading reading) => ApplyAsync(reading);

    private async Task ApplyAsync(DeviceReading reading)
    {
        var profile = DeviceProfiles.Classify(reading);
        if (profile == Current)
        {
            return;
        }

        Current = profile;
        if (_module is not null)
        {
            await _module.InvokeVoidAsync("mark", profile.Attributes);
        }

        Changed?.Invoke();
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_module is not null)
            {
                await _module.InvokeVoidAsync("stop");
                await _module.DisposeAsync();
            }
        }
        catch (JSDisconnectedException)
        {
            // The page is gone.
        }

        _self?.Dispose();
    }
}
