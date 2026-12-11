using Microsoft.JSInterop;

namespace SmartSpare.Web.Client.Layout;

/// <summary>
/// The light or dark theme the user chose (#587): stored in the browser's localStorage by <c>wwwroot/js/theme.js</c>; no
/// stored choice means the system's <c>prefers-color-scheme</c> decides. Storage errors never reach the UI.
/// </summary>
public sealed class ThemePreference(IJSRuntime js)
{
    private IJSObjectReference? _module;

    /// <summary>True for dark, false for light, null when the user has not chosen (follow the system).</summary>
    public async Task<bool?> LoadAsync()
    {
        try
        {
            if (await ModuleAsync() is not { } module)
            {
                return null;
            }

            return await module.InvokeAsync<string?>("load") switch
            {
                "dark" => true,
                "light" => false,
                _ => null,
            };
        }
        catch (JSException)
        {
            return null;
        }
    }

    public async Task SaveAsync(bool dark)
    {
        try
        {
            if (await ModuleAsync() is { } module)
            {
                await module.InvokeVoidAsync("save", dark ? "dark" : "light");
            }
        }
        catch (JSException)
        {
            // Not stored; the choice lasts for this page.
        }
    }

    private async Task<IJSObjectReference?> ModuleAsync() =>
        _module ??= await js.InvokeAsync<IJSObjectReference?>("import", "./js/theme.js");
}
