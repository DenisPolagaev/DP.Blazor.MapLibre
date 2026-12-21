using Microsoft.JSInterop;

namespace DP.Blazor.MapLibre.NightLayerPlugin;

/// <summary>
/// MapLibre plugin that shades the part of the map where the sun is below the horizon.
/// The terminator polygon is built from the current sun position and rendered as a GeoJSON fill
/// layer, so the plugin has no external JavaScript dependency.
/// Register with the map in <c>OnAfterRenderAsync</c>, then call <see cref="AttachAsync"/> after the
/// map style is loaded (for example from <c>OnLoad</c> or <c>OnStyleLoad</c>).
/// </summary>
/// <remarks>
/// When <see cref="NightLayerOptions.Date"/> is omitted the overlay follows the clock and is
/// recomputed every <see cref="NightLayerOptions.UpdateInterval"/> milliseconds. Set an explicit
/// date (or <c>UpdateInterval = 0</c>) for a static scene.
/// <see cref="DetachAsync()"/> and disposal remove the fill layer and source.
/// </remarks>
public sealed class NightLayerPlugin : MapLibreJsPlugin
{
    #region Fields

    private IJSObjectReference? _map;

    #endregion

    #region Properties

    /// <inheritdoc />
    protected override string ModulePath => "./_content/NightLayerPlugin/NightLayerPlugin.js";

    /// <summary>Whether the night overlay is currently attached to the map.</summary>
    public bool IsActive => IsAttached;

    private IJSObjectReference MapReference =>
        _map ?? throw new InvalidOperationException($"{nameof(NightLayerPlugin)} is not bound to a map.");

    #endregion

    #region Public API

    /// <summary>
    /// Adds or replaces the night overlay using <paramref name="options"/>.
    /// Calling without options uses a black fill at 55% opacity and follows the current time.
    /// </summary>
    public async ValueTask AttachAsync(NightLayerOptions? options = null)
    {
        EnsureInitialized();
        await Module.InvokeVoidAsync("attach", MapReference, options ?? new NightLayerOptions());
        MarkAttached();
    }

    /// <summary>Removes the night overlay from the map.</summary>
    public async ValueTask RemoveAsync()
    {
        if (!IsInitialized)
        {
            return;
        }

        await Module.InvokeVoidAsync("detach", MapReference);
        MarkDetached();
    }

    /// <summary>Returns the subsolar point for <paramref name="date"/> (now when omitted).</summary>
    /// <remarks>Does not require the overlay to be attached.</remarks>
    public ValueTask<NightLayerSubsolarPoint> GetSubsolarPointAsync(DateTimeOffset? date = null)
    {
        EnsureInitialized();
        return Module.InvokeAsync<NightLayerSubsolarPoint>("getSubsolarPointForDate", MapReference, date);
    }

    /// <summary>Returns the fixed date of the overlay, or <see langword="null"/> when it follows the clock.</summary>
    public ValueTask<DateTimeOffset?> GetDateAsync() => CallAsync<DateTimeOffset?>("getDate");

    /// <summary>Sets the date used for the terminator; <see langword="null"/> follows the current time.</summary>
    public ValueTask SetDateAsync(DateTimeOffset? date) => CallVoidAsync("setDate", date);

    /// <summary>Returns the fill opacity of the night area.</summary>
    public ValueTask<double> GetOpacityAsync() => CallAsync<double>("getOpacity");

    /// <summary>Sets the fill opacity of the night area (0–1).</summary>
    public ValueTask SetOpacityAsync(double opacity)
    {
        if (opacity is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(opacity), opacity, "Opacity must be between 0 and 1.");
        }

        return CallVoidAsync("setOpacity", opacity);
    }

    /// <summary>Sets the fill color of the night area.</summary>
    public ValueTask SetColorAsync(string color)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(color);
        return CallVoidAsync("setColor", color);
    }

    /// <summary>Returns the terminator refresh interval in milliseconds.</summary>
    public ValueTask<int> GetUpdateIntervalAsync() => CallAsync<int>("getUpdateInterval");

    /// <summary>Sets the terminator refresh interval in milliseconds; <c>0</c> freezes the overlay.</summary>
    public ValueTask SetUpdateIntervalAsync(int interval)
    {
        if (interval < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(interval), interval, "Interval cannot be negative.");
        }

        return CallVoidAsync("setUpdateInterval", interval);
    }

    /// <summary>Recomputes the terminator for the current date without changing any option.</summary>
    public ValueTask RefreshAsync() => CallVoidAsync("refresh");

    #endregion

    #region Lifecycle Overrides

    /// <inheritdoc />
    protected override ValueTask OnModuleLoadedAsync(IJSObjectReference map, CancellationToken cancellationToken)
    {
        _map = map;
        return base.OnModuleLoadedAsync(map, cancellationToken);
    }

    /// <inheritdoc />
    protected override ValueTask OnDetachModuleAsync(CancellationToken cancellationToken) =>
        Module.InvokeVoidAsync("detach", cancellationToken, MapReference);

    /// <inheritdoc />
    protected override async ValueTask OnModuleDisposingAsync()
    {
        var map = _map;
        try
        {
            if (map is not null)
            {
                await Module.InvokeVoidAsync("dispose", map);
            }
        }
        finally
        {
            _map = null;
        }
    }

    #endregion

    #region Private Helpers

    private ValueTask CallVoidAsync(string method, params object?[] args)
    {
        EnsureAttached();
        return Module.InvokeVoidAsync(method, WithMap(args));
    }

    private ValueTask<T> CallAsync<T>(string method, params object?[] args)
    {
        EnsureAttached();
        return Module.InvokeAsync<T>(method, WithMap(args));
    }

    private object?[] WithMap(object?[] args)
    {
        var withMap = new object?[args.Length + 1];
        withMap[0] = MapReference;
        args.CopyTo(withMap, 1);
        return withMap;
    }

    private void EnsureAttached()
    {
        EnsureInitialized();
        if (!IsAttached)
        {
            throw new InvalidOperationException(
                $"{nameof(NightLayerPlugin)} is not attached. Call AttachAsync before using its members.");
        }
    }

    #endregion
}
