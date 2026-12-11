using System.Collections.Concurrent;
using System.Text.Json;
using DP.Blazor.MapLibre.Models.Control;
using Microsoft.JSInterop;

namespace DP.Blazor.MapLibre.InspectPlugin;

/// <summary>
/// MapLibre plugin that adds an inspect control showing all features of vector sources and their
/// properties on hover (<see href="https://github.com/geoql/maplibre-gl-inspect">maplibre-gl-inspect</see>).
/// Register with the map in <c>OnAfterRenderAsync</c>, then call <see cref="AddControlAsync"/>
/// after the map is ready.
/// </summary>
public sealed class InspectPlugin : MapLibreControlPlugin<InspectOptions>
{
    #region Fields

    private readonly ConcurrentDictionary<string, DotNetObjectReference<CallbackHandler>> _references = new();

    #endregion

    #region Properties

    /// <inheritdoc />
    protected override string ModulePath => "./_content/InspectPlugin/InspectPlugin.js";

    #endregion

    #region Public API

    /// <summary>
    /// Adds the inspect control to the map. Replaces a control added earlier by this plugin.
    /// </summary>
    public async ValueTask AddControlAsync(
        InspectOptions? options = null,
        ControlPosition position = ControlPosition.TopRight)
    {
        await AddControlCoreAsync(options, ToPositionName(position));
    }

    /// <summary>Removes the inspect control from the map and releases toggle listeners.</summary>
    public async ValueTask RemoveControlAsync()
    {
        try
        {
            await RemoveControlCoreAsync();
        }
        finally
        {
            ReleaseListeners();
        }
    }

    /// <summary>Shows or hides the inspect map, as the control button does.</summary>
    public ValueTask ToggleInspectorAsync()
    {
        EnsureControlAdded();
        return Module.InvokeVoidAsync("toggleInspector", Map);
    }

    /// <summary>Switches the control theme at runtime.</summary>
    public ValueTask SetThemeAsync(InspectTheme theme)
    {
        EnsureControlAdded();
        return Module.InvokeVoidAsync("setTheme", Map, theme);
    }

    /// <summary>Returns the active theme of the control.</summary>
    public ValueTask<InspectTheme> GetThemeAsync()
    {
        EnsureControlAdded();
        return Module.InvokeAsync<InspectTheme>("getTheme", Map);
    }

    /// <summary>Rebuilds the inspect layers and popups from the current map style.</summary>
    public ValueTask RenderAsync()
    {
        EnsureControlAdded();
        return Module.InvokeVoidAsync("render", Map);
    }

    /// <summary>
    /// Subscribes to the control toggle callback. The listener stays active until it is removed,
    /// the control is removed, or the plugin is detached or disposed.
    /// </summary>
    public async Task<Listener> AddToggleListenerAsync(Action<InspectToggleEventArgs> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        EnsureInitialized();

        var callback = new CallbackHandler(
            Module,
            string.Empty,
            "toggle",
            handler,
            typeof(InspectToggleEventArgs),
            "offListener",
            CallbackHandler.CreateTypedInvoker<InspectToggleEventArgs>(handler));
        var reference = DotNetObjectReference.Create(callback);

        try
        {
            var listenerId = await Module.InvokeAsync<string>("onToggle", Map, reference);
            callback.Attach(reference, listenerId, id => _references.TryRemove(id, out _));
            _references[listenerId] = reference;
            return new Listener(callback);
        }
        catch
        {
            reference.Dispose();
            throw;
        }
    }

    #endregion

    #region Lifecycle Overrides

    /// <inheritdoc />
    protected override async ValueTask OnDetachModuleAsync(CancellationToken cancellationToken)
    {
        try
        {
            await base.OnDetachModuleAsync(cancellationToken);
        }
        finally
        {
            ReleaseListeners();
        }
    }

    /// <inheritdoc />
    protected override async ValueTask OnModuleDisposingAsync()
    {
        try
        {
            await base.OnModuleDisposingAsync();
        }
        finally
        {
            ReleaseListeners();
        }
    }

    #endregion

    #region Private Helpers

    private void EnsureControlAdded()
    {
        EnsureInitialized();
        if (!ControlAdded)
        {
            throw new InvalidOperationException(
                $"{nameof(InspectPlugin)} has no control on the map. Call AddControlAsync first.");
        }
    }

    private void ReleaseListeners()
    {
        foreach (var listenerId in _references.Keys.ToArray())
        {
            if (_references.TryRemove(listenerId, out var removed))
            {
                removed.Dispose();
            }
        }
    }

    // The JS side expects the MapLibre position name ("top-right"); the enum already carries
    // that name through its JSON converter, so the same serializer keeps both representations in sync.
    private static string ToPositionName(ControlPosition position) =>
        JsonSerializer.Serialize(position).Trim('"');

    #endregion
}
