using System.Reflection;
using Microsoft.JSInterop;

namespace DP.Blazor.MapLibre;

/// <summary>
/// Loads plugin JavaScript modules after making sure the MapLibre GL JS bundle is available.
/// </summary>
public static class MapLibrePluginModules
{
    /// <summary>Static asset path of the core interop module, which owns <c>prepareMapLibreGl</c>.</summary>
    public const string CoreModulePath = "./_content/DP.Blazor.MapLibre/MapLibre.razor.js";

    /// <summary>Static asset path of the shared plugin helpers (per-map state, asset loading).</summary>
    public const string RuntimeModulePath = "./_content/DP.Blazor.MapLibre/PluginRuntime.js";

    /// <summary>
    /// Cache-busting token for the library's own static assets (the core module, the plugin runtime and
    /// every plugin module). Hosts that serve <c>_content</c> immutably would otherwise keep an older
    /// module after the package is upgraded; the MapLibre bundle itself is busted by
    /// <see cref="MapLibreGl.Version"/>.
    /// </summary>
    public static string AssetsVersion { get; } = ResolveAssetsVersion();

    /// <summary>
    /// Appends <see cref="AssetsVersion"/> to an asset path as a query string
    /// (<c>"./x.js"</c> becomes <c>"./x.js?v=2.1.2"</c>).
    /// </summary>
    public static string WithVersion(string modulePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modulePath);

        var separator = modulePath.Contains('?') ? '&' : '?';
        return $"{modulePath}{separator}v={Uri.EscapeDataString(AssetsVersion)}";
    }

    /// <summary>
    /// Ensures <c>globalThis.maplibregl</c> is ready (idempotent), then imports the plugin module at
    /// <paramref name="modulePath"/>.
    /// </summary>
    public static async Task<IJSObjectReference> ImportAsync(IJSRuntime runtime, string modulePath)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentException.ThrowIfNullOrWhiteSpace(modulePath);

        await using (var core = await runtime.InvokeAsync<IJSObjectReference>("import", WithVersion(CoreModulePath)))
        {
            await core.InvokeVoidAsync("prepareMapLibreGl", MapLibreGl.Version);
        }

        return await runtime.InvokeAsync<IJSObjectReference>("import", WithVersion(modulePath));
    }

    private static string ResolveAssetsVersion()
    {
        var assembly = typeof(MapLibrePluginModules).Assembly;

        var informational = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            return informational;
        }

        var fileVersion = assembly
            .GetCustomAttribute<AssemblyFileVersionAttribute>()?
            .Version;
        return string.IsNullOrWhiteSpace(fileVersion) ? "0" : fileVersion;
    }
}
