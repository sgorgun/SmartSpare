using Microsoft.JSInterop;

namespace SmartSpare.Web.Client.Layout;

/// <summary>
/// The text scale the user chose (#604): stored in the browser's localStorage by <c>wwwroot/js/display.js</c>, as the
/// theme is (<see cref="ThemePreference"/>); no stored choice means normal. Storage errors never reach the UI.
/// </summary>
public sealed class TextScalePreference(IJSRuntime js)
{
    private IJSObjectReference? _module;

    /// <summary>Reads the stored scale and applies it to the page.</summary>
    public async Task<TextScale> LoadAsync()
    {
        try
        {
            if (await ModuleAsync() is not { } module)
            {
                return TextScale.Normal;
            }

            var scale = TextScales.Parse(await module.InvokeAsync<string?>("load"));
            await module.InvokeVoidAsync("apply", TextScales.Name(scale));
            return scale;
        }
        catch (JSException)
        {
            return TextScale.Normal;
        }
    }

    public async Task SaveAsync(TextScale scale)
    {
        try
        {
            if (await ModuleAsync() is { } module)
            {
                await module.InvokeVoidAsync("save", TextScales.Name(scale));
            }
        }
        catch (JSException)
        {
            // Not applied; the page keeps its size.
        }
    }

    private async Task<IJSObjectReference?> ModuleAsync() =>
        _module ??= await js.InvokeAsync<IJSObjectReference?>("import", "./js/display.js");
}
