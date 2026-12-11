using System.Collections.Concurrent;
using System.Text.Json;
using DP.Blazor.MapLibre.Models;
using DP.Blazor.MapLibre.Models.Control;
using Microsoft.JSInterop;

namespace DP.Blazor.MapLibre.DirectionsPlugin;

/// <summary>
/// MapLibre plugin that shows routing directions with interactive waypoints
/// (<see href="https://github.com/maplibre/maplibre-gl-directions">maplibre-gl-directions</see>).
/// Register with the map in <c>OnAfterRenderAsync</c>, then call <see cref="AttachAsync"/> after the
/// map style is loaded (for example from <c>OnLoad</c>).
/// </summary>
/// <remarks>
/// The upstream plugin supports any OSRM- or Mapbox Directions API-compatible provider. The default
/// endpoint is the public OSRM demo server; set <see cref="DirectionsOptions.Api"/> for production use.
/// </remarks>
public sealed class DirectionsPlugin : MapLibreJsPlugin
{
    #region Fields

    private IJSObjectReference? _map;
    private bool _loadingIndicatorAdded;

    // Listener id -> .NET callback reference. Entries are released when the listener is removed,
    // when the plugin is detached and when it is disposed.
    private readonly ConcurrentDictionary<string, DotNetObjectReference<CallbackHandler>> _references = new();

    #endregion

    #region Properties

    /// <inheritdoc />
    protected override string ModulePath => "./_content/DirectionsPlugin/DirectionsPlugin.js";

    /// <summary>Whether directions are currently attached to the map.</summary>
    public bool IsActive => IsAttached;

    private IJSObjectReference MapReference =>
        _map ?? throw new InvalidOperationException($"{nameof(DirectionsPlugin)} is not bound to a map.");

    #endregion

    #region Public API

    /// <summary>
    /// Creates or replaces the directions instance. Calling without options uses the upstream defaults.
    /// </summary>
    /// <remarks>
    /// Replacing an attached instance also removes its event listeners; subscribe again after attaching.
    /// </remarks>
    public async ValueTask AttachAsync(DirectionsOptions? options = null)
    {
        EnsureInitialized();
        if (IsAttached)
        {
            // The JavaScript instance is destroyed and recreated, so the old .NET references are stale.
            ReleaseListeners();
        }

        await Module.InvokeVoidAsync("attach", MapReference, options ?? new DirectionsOptions());
        MarkAttached();
    }

    /// <summary>
    /// Replaces all waypoints and re-fetches the routes. <paramref name="profiles"/> optionally sets a
    /// routing profile per leg; otherwise the configured profile is used.
    /// </summary>
    public ValueTask SetWaypointsAsync(IReadOnlyList<LngLat> waypoints, IReadOnlyList<string>? profiles = null)
    {
        ArgumentNullException.ThrowIfNull(waypoints);
        return CallVoidAsync("setWaypoints", waypoints, profiles);
    }

    /// <summary>Returns all waypoint coordinates in order.</summary>
    public ValueTask<LngLat[]> GetWaypointsAsync() => CallAsync<LngLat[]>("getWaypoints");

    /// <summary>Adds a waypoint at <paramref name="waypoint"/> and re-fetches the routes.</summary>
    public ValueTask AddWaypointAsync(LngLat waypoint, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(waypoint);
        return CallVoidAsync("addWaypoint", waypoint, index);
    }

    /// <summary>Removes the waypoint at <paramref name="index"/> and re-fetches the routes.</summary>
    public ValueTask RemoveWaypointAsync(int index) => CallVoidAsync("removeWaypoint", index);

    /// <summary>
    /// Sets waypoint bearings. Has no effect unless <see cref="DirectionsOptions.Bearings"/> is enabled.
    /// Use a <see langword="null"/> entry for a waypoint without a bearing.
    /// </summary>
    public ValueTask SetWaypointsBearingsAsync(IReadOnlyList<DirectionsWaypointBearing?> bearings) =>
        CallVoidAsync("setWaypointsBearings", bearings);

    /// <summary>Returns waypoint bearings, or an empty array when bearings are not enabled.</summary>
    public ValueTask<DirectionsWaypointBearing?[]> GetWaypointsBearingsAsync() =>
        CallAsync<DirectionsWaypointBearing?[]>("getWaypointsBearings");

    /// <summary>Whether the user can add, move and remove waypoints by interacting with the map.</summary>
    public ValueTask<bool> GetInteractiveAsync() => CallAsync<bool>("getInteractive");

    /// <summary>Enables or disables user interaction with the drawn features.</summary>
    public ValueTask SetInteractiveAsync(bool interactive) => CallVoidAsync("setInteractive", interactive);

    /// <summary>Whether features are highlighted on hover while interaction is disabled.</summary>
    public ValueTask<bool> GetHoverableAsync() => CallAsync<bool>("getHoverable");

    /// <summary>Allows hover effects while <see cref="SetInteractiveAsync"/> is <see langword="false"/>.</summary>
    public ValueTask SetHoverableAsync(bool hoverable) => CallVoidAsync("setHoverable", hoverable);

    /// <summary>Whether the user can switch to alternative routes while hovering.</summary>
    public ValueTask<bool> GetAllowRouteSwitchAsync() => CallAsync<bool>("getAllowRouteSwitch");

    /// <summary>Allows or forbids switching to alternative routes while hovering.</summary>
    public ValueTask SetAllowRouteSwitchAsync(bool allow) => CallVoidAsync("setAllowRouteSwitch", allow);

    /// <summary>Removes waypoints, snappoints, routes and other traces from the map.</summary>
    public ValueTask ClearAsync() => CallVoidAsync("clear");

    /// <summary>Aborts the routing request currently in flight, when there is one.</summary>
    public ValueTask AbortAsync() => CallVoidAsync("abort");

    /// <summary>Adds the optional loading indicator control.</summary>
    public async ValueTask AddLoadingIndicatorAsync(ControlPosition position = ControlPosition.TopLeft)
    {
        await CallVoidAsync("addLoadingIndicator", ToPositionName(position));
        _loadingIndicatorAdded = true;
    }

    /// <summary>Removes the loading indicator control if it was added.</summary>
    public async ValueTask RemoveLoadingIndicatorAsync()
    {
        if (!_loadingIndicatorAdded)
        {
            return;
        }

        await CallVoidAsync("removeLoadingIndicator");
        _loadingIndicatorAdded = false;
    }

    /// <summary>
    /// Subscribes to a directions event. The payload type depends on the event:
    /// <see cref="DirectionsWaypointEventArgs"/> for waypoint events,
    /// <see cref="DirectionsHoverpointEventArgs"/> for <see cref="DirectionsEventType.BeforeCreateHoverpoint"/>,
    /// <see cref="DirectionsRoutingEventArgs"/> for <see cref="DirectionsEventType.FetchRoutesEnd"/>, and
    /// <see cref="DirectionsEventArgs"/> for the remaining events.
    /// </summary>
    /// <remarks>Cancelable upstream events are observed; this wrapper does not call <c>preventDefault()</c>.</remarks>
    public async Task<Listener> AddEventListenerAsync<T>(DirectionsEventType eventType, Action<T> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        EnsureAttached();

        var callback = new CallbackHandler(
            Module,
            string.Empty,
            "event",
            handler,
            typeof(T),
            "offListener",
            CallbackHandler.CreateTypedInvoker<T>(handler));
        var reference = DotNetObjectReference.Create(callback);

        try
        {
            var listenerId = await Module.InvokeAsync<string>(
                "onEvent",
                MapReference,
                eventType.ToEventName(),
                reference);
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
    protected override ValueTask OnModuleLoadedAsync(IJSObjectReference map, CancellationToken cancellationToken)
    {
        _map = map;
        return base.OnModuleLoadedAsync(map, cancellationToken);
    }

    /// <inheritdoc />
    protected override async ValueTask OnDetachModuleAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Module.InvokeVoidAsync("detach", cancellationToken, MapReference);
        }
        finally
        {
            _loadingIndicatorAdded = false;
            ReleaseListeners();
        }
    }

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
            _loadingIndicatorAdded = false;
            ReleaseListeners();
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
                $"{nameof(DirectionsPlugin)} is not attached. Call AttachAsync before using its members.");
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

    // The JS side expects the MapLibre position name ("top-left"); the enum already carries
    // that name through its JSON converter, so the same serializer keeps both representations in sync.
    private static string ToPositionName(ControlPosition position) =>
        JsonSerializer.Serialize(position).Trim('"');

    #endregion
}
