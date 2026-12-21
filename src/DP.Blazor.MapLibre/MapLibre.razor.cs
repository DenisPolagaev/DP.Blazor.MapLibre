using DP.Blazor.MapLibre.Models;
using DP.Blazor.MapLibre.Models.Camera;
using DP.Blazor.MapLibre.Models.Clustering;
using DP.Blazor.MapLibre.Models.Control;
using DP.Blazor.MapLibre.Models.Event;
using DP.Blazor.MapLibre.Models.Feature;
using DP.Blazor.MapLibre.Models.Image;
using DP.Blazor.MapLibre.Models.Layers;
using DP.Blazor.MapLibre.Models.Request;
using DP.Blazor.MapLibre.Models.Padding;
using DP.Blazor.MapLibre.Models.Sources;
using DP.Blazor.MapLibre.Models.Sprite;
using DP.Blazor.MapLibre.Models.LayerFeatures;
using DP.Blazor.MapLibre.Models.Marker;
using DP.Blazor.MapLibre.Models.Style;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using OneOf;
using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DP.Blazor.MapLibre;

public partial class MapLibre : ComponentBase, IAsyncDisposable
{
    private BulkTransaction? _bulkTransaction;

    /// <summary>
    /// Provides access to the JavaScript runtime environment for executing interop calls.
    /// Used to interact with JavaScript modules and invoke JavaScript functions.
    /// </summary>
    [Inject]
    private IJSRuntime JsRuntime { get; set; } = null!;

    /// <summary>
    /// Logger for non-fatal map and plugin failures. Defaults to a no-op logger when none is registered.
    /// </summary>
    [Inject]
    private ILogger<MapLibre> Logger { get; set; } = NullLogger<MapLibre>.Instance;

    /// <summary>
    /// Represents the JavaScript module reference used to interact with the MapLibre map instance in the Blazor component.
    /// This is dynamically loaded and utilized to invoke JavaScript functions for map initialization and operations.
    /// </summary>
    private IJSObjectReference _jsModule = null!;

    /// <summary>
    /// Active event listeners registered on this map instance, keyed by listener id.
    /// </summary>
    private readonly ConcurrentDictionary<string, CallbackHandler> _listeners = new();

    /// <summary>
    /// Encapsulates a reference to the current .NET instance of the Map component, enabling JavaScript interop calls
    /// to invoke methods on the .NET object.
    /// Used to facilitate communication between JavaScript and the .NET component.
    /// </summary>
    private DotNetObjectReference<MapLibre> _dotNetObjectReference = null!;

    /// <summary>
    /// A collection of custom plugins that extend the functionality of the MapLibre map.
    /// </summary>
    private readonly List<IMapLibrePlugin> _plugins = new();

    /// <summary>
    /// Represents the MapLibre map object instance that is created and managed by this component.
    /// </summary>
    private IJSObjectReference _mapObject = null!;

    /// <summary>
    /// The raw MapLibre GL JS map object (<c>maplibregl.Map</c>). Use this to call a MapLibre GL JS
    /// method that this library hasn't wrapped yet, without having to write a JS file or a plugin, e.g.
    /// <c>await Map.NativeMap.InvokeVoidAsync("rotateTo", bearing, new { duration = 0 });</c>.
    /// </summary>
    public IJSObjectReference NativeMap => _mapObject;

    private DotNetObjectReference<TransformConstrainCallbackHandler>? _transformConstrainReference;

    private DotNetObjectReference<TransformRequestCallbackHandler>? _transformRequestReference;

    private DotNetObjectReference<MissingStyleImageResolverCallbackHandler>? _missingStyleImageResolverReference;

    private readonly ConcurrentDictionary<string, DotNetObjectReference<CustomLayerHandler>> _customLayerHandlers = new();

    private readonly ConcurrentDictionary<Guid, MapMarker> _markers = new();
    private readonly ConcurrentDictionary<Guid, MapPopup> _popups = new();

    private string? _mapContainerId;
    private bool _disposed;

    /// <summary>
    /// JavaScript interop container key (set during initialization).
    /// </summary>
    private string JsContainerId => _mapContainerId ?? MapId;

    internal string InteropContainerId => JsContainerId;

    private static JsonSerializerOptions LayerFeatureSerializer => MapLibreJsonSerializer.Options;

    #region Parameters

    /// <summary>
    /// The HTML element in which MapLibre GL JS will render the map, or the element's string id.
    /// The specified element must have no children.
    /// MapLibre also accepts an <c>HTMLElement</c> from another window (for example an iframe document).
    /// </summary>
    [Parameter]
    public string MapId { get; set; } = $"map-{Guid.NewGuid()}";

    /// <summary>
    /// Specifies the width of the map component. Can be set using valid CSS width values (e.g., "100%", "500px").
    /// Defaults to "100%".
    /// </summary>
    [Parameter]
    public string Width { get; set; } = "100%";

    /// <summary>
    /// Specifies the height of the map component.
    /// Accepts values in CSS units (e.g., "500px", "100%") to determine the vertical size of the map.
    /// </summary>
    [Parameter]
    public string Height { get; set; } = "500px";

    /// <summary>
    /// Represents the configuration options used to initialize a MapLibre map.
    /// These options allow customization of various map properties such as style, zoom, center, and interactions.
    /// </summary>
    [Parameter]
    public MapOptions Options { get; set; } = new();

    /// <summary>
    /// Optional transform constraint applied during map initialization (MapLibre 5.10+).
    /// </summary>
    [Parameter]
    public Func<TransformConstrainState, TransformConstrainState>? TransformConstrain { get; set; }

    /// <summary>
    /// Optional CSS class names. If given, these will be included in the class attribute of the component.
    /// </summary>
    [Parameter]
    public virtual string? Class { get; set; } = null;

    /// <summary>
    /// Callback event that is triggered when the map completes loading.
    /// Allows users to execute custom logic upon the successful initialization of the map.
    /// </summary>
    [Parameter]
    public EventCallback<EventArgs> OnLoad { get; set; }

    /// <summary>
    /// Callback event that is triggered when the map style completes loading.
    /// Also fires after <see cref="SetStyle"/> applies a JSON style diff (<c>diff: true</c>) (MapLibre 5.16+).
    /// </summary>
    [Parameter]
    public EventCallback<EventArgs> OnStyleLoad { get; set; }

    /// <summary>
    /// Callback event that is triggered when MapLibre reports an asynchronous error
    /// (e.g. failing to load the base style or source tiles).
    /// </summary>
    [Parameter]
    public EventCallback<MapErrorEvent> OnMapError { get; set; }

    /// <summary>
    /// When true, every plugin type registered with <c>AddMapLibrePlugin&lt;TPlugin&gt;()</c> is instantiated for this
    /// map and registered automatically. Each map gets its own instances. Defaults to <c>false</c>.
    /// </summary>
    [Parameter]
    public bool UseRegisteredPlugins { get; set; }

    /// <summary>
    /// Plugin instances to register with this map. Each one is initialized by its own registration, so a
    /// plugin is ready when <see cref="RegisterPlugin"/> completes. The map owns and disposes them.
    /// </summary>
    [Parameter]
    public IEnumerable<IMapLibrePlugin>? Plugins { get; set; }

    [Inject]
    private IServiceProvider Services { get; set; } = null!;

    private AsyncServiceScope? _pluginScope;
    private bool _registeredPluginTypes;

    #endregion

    /// <inheritdoc />
    protected override void OnParametersSet()
    {
        if (UseRegisteredPlugins && !_registeredPluginTypes)
        {
            _registeredPluginTypes = true;
            var registry = Services.GetService<MapLibrePluginRegistry>();
            if (registry is not null)
            {
                foreach (var pluginType in registry.PluginTypes)
                {
                    _pluginScope ??= Services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
                    var plugin = (IMapLibrePlugin)_pluginScope.Value.ServiceProvider.GetRequiredService(pluginType);
                    QueuePluginForSetup(plugin);
                }
            }
        }

        if (Plugins is not null)
        {
            foreach (var plugin in Plugins.ToArray())
            {
                QueuePluginForSetup(plugin);
            }
        }
    }

    /// <summary>
    /// Adds a plugin that is supplied as a component parameter before the map is created. The
    /// setup loop in <see cref="OnAfterRenderAsync"/> initializes it; waiting here would block
    /// the first render that creates the JavaScript map.
    /// </summary>
    private void QueuePluginForSetup(IMapLibrePlugin plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        if (_plugins.Contains(plugin))
        {
            return;
        }

        if (plugin is MapLibrePluginBase pluginBase)
        {
            pluginBase.Logger = Logger;
        }

        _plugins.Add(plugin);
    }

    /// <summary>
    /// Invokes the OnStyleLoad event callback when the map style has been loaded.
    /// </summary>
    [JSInvokable]
    public async Task OnStyleLoadCallback()
    {
        await OnStyleLoad.InvokeAsync(EventArgs.Empty);
    }

    [JSInvokable]
    public async Task OnErrorCallback(MapErrorEvent error)
    {
        if (OnMapError.HasDelegate)
        {
            await OnMapError.InvokeAsync(error);
        }
    }


    /// <summary>
    /// Invokes the OnLoad event callback when the map component has fully loaded.
    /// </summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [JSInvokable]
    public async Task OnLoadCallback()
    {
        await WaitForMapInstanceAsync();
        await OnLoad.InvokeAsync(EventArgs.Empty);
    }

    private async Task WaitForMapInstanceAsync()
    {
        if (_jsModule is null)
        {
            throw new InvalidOperationException("Map JavaScript module is not initialized.");
        }

        // Deterministic handshake with the setup below: the map's "load" handler can run from a microtask
        // before initializeMap()'s promise reaches this side, so wait for the map reference to be stored.
        await _mapInstanceCreated.Task;

        if (_mapObject is null)
        {
            throw new InvalidOperationException(
                $"Map instance for container '{JsContainerId}' is not registered. Ensure the map finished initializing before handling OnLoad.",
                _mapInstanceError);
        }
    }

    #region Setup

    /// <summary>
    /// Completes when the first render has either stored the JavaScript map reference or failed, so
    /// <see cref="OnLoadCallback"/> can wait for it without polling.
    /// </summary>
    private readonly TaskCompletionSource _mapInstanceCreated = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Setup failure reported to callbacks that waited for the map reference.</summary>
    private Exception? _mapInstanceError;

    /// <summary>
    /// Initialization task per plugin. It lets concurrent registrations and the setup loop share
    /// one initialization and wait for it instead of using a plugin that is still being initialized.
    /// </summary>
    private readonly Dictionary<IMapLibrePlugin, Task> _pluginInitializations = [];

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
            return;
        }

        try
        {
            _jsModule = await JsRuntime.InvokeAsync<IJSObjectReference>("import",
                MapLibrePluginModules.WithVersion(MapLibrePluginModules.CoreModulePath));

            // MapLibre GL JS v6 is ESM-only; prepareMapLibreGl exposes the exports as a mutable globalThis.maplibregl.
            await InvokeMapJsVoidAsync("prepareMapLibreGl", MapLibreGl.Version);

            _dotNetObjectReference = DotNetObjectReference.Create(this);

            // Each component's DOM id is MapId; reset string containers so shared MapOptions instances work.
            if (Options.Container is null or string)
            {
                Options.Container = MapId;
            }

            _mapContainerId = Options.Container as string ?? MapId;

            if (TransformConstrain is not null)
            {
                _transformConstrainReference =
                    DotNetObjectReference.Create(new TransformConstrainCallbackHandler(TransformConstrain));
            }

            _mapObject = await InvokeMapJsAsync<IJSObjectReference>(
                "initializeMap", Options, _dotNetObjectReference, _transformConstrainReference);

            // The map reference is stored: release callbacks that were waiting for it (the "load" event can
            // reach .NET before initializeMap's promise returns here).
            _mapInstanceCreated.TrySetResult();

            // Load the plugins after the map has been initialized. Plugins registered while this loop
            // runs (for example from a child component's OnAfterRender) already own an initialization
            // task and are skipped here through _pluginInitializations.
            IMapLibrePlugin? next;
            while ((next = _plugins.FirstOrDefault(p => !_pluginInitializations.ContainsKey(p))) is not null)
            {
                await InitializePluginOrRemoveAsync(next);
            }
        }
        catch (Exception exception)
        {
            if (_mapObject is null)
            {
                // The map reference was never stored: tell waiters instead of leaving them pending.
                _mapInstanceError = exception;
            }

            _mapInstanceCreated.TrySetResult();
            throw;
        }
    }

    /// <summary>
    /// Initializes a plugin. A failing plugin is logged, detached from the registry and disposed, so one broken
    /// plugin cannot stop the map or the other plugins from working.
    /// </summary>
    private async Task InitializePluginOrRemoveAsync(IMapLibrePlugin plugin)
    {
        try
        {
            await SchedulePluginInitializationAsync(plugin);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogError(ex, "Plugin '{Plugin}' failed to initialize on map '{ContainerId}' and was removed.",
                plugin.GetType().Name, JsContainerId);
        }
    }

    /// <summary>
    /// Starts plugin initialization once and caches the task. A second caller waits for the same
    /// initialization instead of observing a plugin that is not ready yet. A failed initialization
    /// removes and disposes the plugin before completing the task with the exception.
    /// </summary>
    private Task SchedulePluginInitializationAsync(
        IMapLibrePlugin plugin,
        CancellationToken cancellationToken = default)
    {
        if (_pluginInitializations.TryGetValue(plugin, out var existing))
        {
            return existing;
        }

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _pluginInitializations[plugin] = completion.Task;
        _ = InitializePluginCoreAsync(plugin, completion, cancellationToken);
        return completion.Task;
    }

    private async Task InitializePluginCoreAsync(
        IMapLibrePlugin plugin,
        TaskCompletionSource completion,
        CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await InitializeRegisteredPluginAsync(plugin, cancellationToken);
            completion.TrySetResult();
        }
        catch (Exception exception)
        {
            _plugins.Remove(plugin);
            _pluginInitializations.Remove(plugin);
            await DisposePluginSafelyAsync(plugin);
            completion.TrySetException(exception);
        }
    }

    private async Task DisposePluginSafelyAsync(IMapLibrePlugin plugin)
    {
        try
        {
            if (plugin is IMapLibrePluginLifecycle lifecycle)
            {
                await lifecycle.DetachAsync();
            }

            await plugin.DisposeAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning(ex, "Disposing plugin '{Plugin}' failed.", plugin.GetType().Name);
        }
    }

    /// <summary>
    /// Registers a plugin with this map. The map owns disposal of plugins registered through
    /// this method; the application must not dispose them again after map teardown.
    /// The returned task completes only after the plugin is initialized: a plugin registered while the
    /// map is still setting itself up is initialized by this call as soon as the map instance exists,
    /// so the caller can rely on the plugin's JavaScript side (for example add a <c>pmtiles://</c>
    /// source right after registering the protocol plugin) when the task completes.
    /// </summary>
    /// <param name="plugin">The plugin instance.</param>
    /// <param name="cancellationToken">Cancellation token for the plugin initialization.</param>
    public async Task RegisterPlugin(IMapLibrePlugin plugin, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plugin);

        if (!_plugins.Contains(plugin))
        {
            if (plugin is MapLibrePluginBase pluginBase)
            {
                pluginBase.Logger = Logger;
            }

            _plugins.Add(plugin);
        }

        if (_pluginInitializations.TryGetValue(plugin, out var inFlight))
        {
            await inFlight.WaitAsync(cancellationToken);
            return;
        }

        if (_mapObject is null)
        {
            if (_disposed)
            {
                return;
            }

            // No map instance yet: wait until OnAfterRenderAsync creates it and drains the queued
            // plugins (or initialize it ourselves below if the setup loop did not claim it yet).
            await _mapInstanceCreated.Task;
            if (_disposed)
            {
                return;
            }

            if (_mapObject is null)
            {
                throw new InvalidOperationException(
                    "Map JavaScript instance was not created; the plugin cannot be initialized.",
                    _mapInstanceError);
            }
        }

        if (_pluginInitializations.TryGetValue(plugin, out inFlight))
        {
            await inFlight.WaitAsync(cancellationToken);
            return;
        }

        if (!_plugins.Contains(plugin))
        {
            // A failed setup initialization removed and disposed the plugin: do not resurrect it.
            throw new InvalidOperationException(
                $"{plugin.GetType().Name} failed to initialize and was removed from the map.");
        }

        // The map instance exists: initialize now instead of waiting for the setup loop to reach
        // this plugin. Otherwise a caller could add a source that needs the plugin's JavaScript side
        // (MapLibre falls back to fetch for an unknown protocol and drops every request).
        await SchedulePluginInitializationAsync(plugin, cancellationToken)
            .WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Detaches and optionally disposes a previously registered plugin, then removes it from the registry.
    /// </summary>
    /// <param name="plugin">Plugin instance previously passed to <see cref="RegisterPlugin"/>.</param>
    /// <param name="dispose">When true (default), the map disposes the plugin after detach.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task UnRegisterPlugin(
        IMapLibrePlugin plugin,
        bool dispose = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plugin);

        if (!_plugins.Remove(plugin))
        {
            return;
        }

        _pluginInitializations.Remove(plugin);

        cancellationToken.ThrowIfCancellationRequested();

        if (plugin is IMapLibrePluginLifecycle lifecycle)
        {
            await lifecycle.DetachAsync(cancellationToken);
        }

        if (!dispose)
        {
            return;
        }

        try
        {
            await plugin.DisposeAsync();
        }
        catch (JSDisconnectedException)
        {
        }
        catch (JSException ex)
        {
            Logger.LogWarning(ex, "Remove plugin dispose failed.");
        }
        catch (ObjectDisposedException)
        {
        }
    }

    /// <summary>
    /// Sets the map container to a DOM element (for example from an iframe document).
    /// Call before the first render.
    /// </summary>
    public void SetContainer(object containerElement) => Options.Container = containerElement;

    /// <summary>
    /// Returns a reference to the underlying MapLibre GL JS map instance.
    /// </summary>
    public async ValueTask<IJSObjectReference> GetMapAsync() =>
        await InvokeMapJsAsync<IJSObjectReference>("getMap", JsContainerId);

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        foreach (var listener in _listeners.Values)
        {
            try
            {
                await listener.RemoveAsync();
            }
            catch (JSDisconnectedException)
            {
            }
            catch (JSException ex)
            {
                Logger.LogWarning(ex, "Disposing listener failed.");
            }
            catch (ObjectDisposedException)
            {
            }
        }

        _listeners.Clear();

        foreach (var plugin in _plugins.ToArray())
        {
            try
            {
                if (plugin is IMapLibrePluginLifecycle lifecycle)
                {
                    await lifecycle.DetachAsync();
                }

                await plugin.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
            }
            catch (JSException ex)
            {
                Logger.LogWarning(ex, "Disposing plugin failed.");
            }
            catch (ObjectDisposedException)
            {
            }
        }

        _plugins.Clear();
        _pluginInitializations.Clear();

        if (_pluginScope is { } pluginScope)
        {
            _pluginScope = null;
            await pluginScope.DisposeAsync();
        }

        foreach (var marker in _markers.Values)
        {
            try
            {
                await marker.RemoveAsync();
            }
            catch (JSDisconnectedException)
            {
            }
            catch (JSException ex)
            {
                Logger.LogWarning(ex, "Disposing marker failed.");
            }
            catch (ObjectDisposedException)
            {
            }
        }

        _markers.Clear();

        foreach (var popup in _popups.Values)
        {
            try
            {
                await popup.RemoveAsync();
            }
            catch (JSDisconnectedException)
            {
            }
            catch (JSException ex)
            {
                Logger.LogWarning(ex, "Disposing popup failed.");
            }
            catch (ObjectDisposedException)
            {
            }
        }

        _popups.Clear();

        foreach (var value in _customLayerHandlers.Values)
        {
            value.Dispose();
        }

        _customLayerHandlers.Clear();

        _transformConstrainReference?.Dispose();
        _transformConstrainReference = null;
        _transformRequestReference?.Dispose();
        _transformRequestReference = null;

        _missingStyleImageResolverReference?.Dispose();
        _missingStyleImageResolverReference = null;

        try
        {
            // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
            if (_jsModule is not null)
            {
                try
                {
                    await Remove();
                }
                catch (JSException ex)
                {
                    // The map may already be gone on the JS side; the remaining resources must still be released.
                    Logger.LogWarning(ex, "Removing map '{ContainerId}' failed during dispose.", JsContainerId);
                }

                await _jsModule.DisposeAsync();
            }

            if (_mapObject is not null)
            {
                await _mapObject.DisposeAsync();
            }
        }
        catch (JSDisconnectedException)
        {
            // Ignore
            // https://learn.microsoft.com/en-us/aspnet/core/blazor/javascript-interoperability/?view=aspnetcore-8.0#javascript-interop-calls-without-a-circuit
        }
        catch (ObjectDisposedException)
        {
            // JS module may already be disposed when parent and child both participate in teardown.
        }
        finally
        {
            _dotNetObjectReference?.Dispose();
            _dotNetObjectReference = null!;
            // Release a callback still waiting for the map reference; it reports the missing map itself.
            _mapInstanceCreated.TrySetResult();
        }
    }

    private async Task InitializeRegisteredPluginAsync(
        IMapLibrePlugin plugin,
        CancellationToken cancellationToken = default)
    {
        if (plugin is IMapLibrePluginLifecycle lifecycle)
        {
            await lifecycle.InitializeAsync(_mapObject, JsRuntime, cancellationToken);
            return;
        }

        await plugin.Initialize(_mapObject, JsRuntime);
    }

    #endregion

    #region Events

    /// <summary>
    /// Registers a synchronous event listener for a specified event on the map, optionally scoped to a specific layer.
    /// </summary>
    /// <typeparam name="T">The type of the event payload.</typeparam>
    /// <param name="eventName">The name of the event to listen for (e.g., "click", "mousemove").</param>
    /// <param name="handler">The synchronous callback action to execute when the event occurs.</param>
    /// <param name="layer">The optional layer ID where the event listener should be applied.</param>
    /// <param name="throttleMs">Optional throttle interval in milliseconds (useful for mousemove).</param>
    /// <returns>A <see cref="Listener"/> instance that allows removal of the registered listener.</returns>
    public Task<Listener> AddListener<T>(string eventName, Action<T> handler, object? layer = null, int? throttleMs = null) =>
        AddListenerInternal<T>(eventName, handler, layer, throttleMs);

    /// <summary>
    /// Registers an asynchronous event listener for a specified event on the map, optionally scoped to a specific layer.
    /// </summary>
    /// <typeparam name="T">The type of the event payload.</typeparam>
    /// <param name="eventName">The name of the event to listen for (e.g., "click", "mousemove").</param>
    /// <param name="handler">The asynchronous callback action to execute when the event occurs.</param>
    /// <param name="layer">The optional layer ID where the event listener should be applied.</param>
    /// <param name="throttleMs">Optional throttle interval in milliseconds (useful for mousemove).</param>
    /// <returns>A <see cref="Listener"/> instance that allows removal of the registered listener.</returns>
    public Task<Listener> AddAsyncListener<T>(string eventName, Func<T, Task> handler, object? layer = null, int? throttleMs = null) =>
        AddListenerInternal<T>(eventName, handler, layer, throttleMs);

    public Task<Listener> AddListener<T>(string eventName, Action<T> handler, int? throttleMs, params string[] layerIds) =>
        AddListenerInternal<T>(eventName, handler, layerIds.Length > 0 ? layerIds : null, throttleMs);

    public Task<Listener> AddAsyncListener<T>(string eventName, Func<T, Task> handler, int? throttleMs, params string[] layerIds) =>
        AddListenerInternal<T>(eventName, handler, layerIds.Length > 0 ? layerIds : null, throttleMs);

    public Task<Listener> AddListener<T>(string eventName, Action<T> handler, params string[] layerIds) =>
        AddListenerInternal<T>(eventName, handler, layerIds.Length > 0 ? layerIds : null);

    public Task<Listener> AddAsyncListener<T>(string eventName, Func<T, Task> handler, params string[] layerIds) =>
        AddListenerInternal<T>(eventName, handler, layerIds.Length > 0 ? layerIds : null);

    private async Task<Listener> AddListenerInternal<T>(string eventName, Delegate handler, object? layer = null, int? throttleMs = null)
    {
        var callback = new CallbackHandler(
            _jsModule,
            JsContainerId,
            eventName,
            handler,
            typeof(T),
            typedInvoker: CallbackHandler.CreateTypedInvoker<T>(handler));
        var reference = DotNetObjectReference.Create(callback);
        var listenerId = await InvokeMapJsAsync<string>("on", JsContainerId, eventName, reference, layer, throttleMs);
        callback.Attach(reference, listenerId, id => _listeners.TryRemove(id, out _));
        _listeners[listenerId] = callback;

        return new Listener(callback);
    }

    /// <summary>
    /// Registers a throttled hover listener that hit-tests in JavaScript and sends full
    /// feature payloads to .NET only when the rendered feature set changes.
    /// </summary>
    public async Task<Listener> AddFeatureHoverListener(
        Func<MapMouseEvent, Task> handler,
        IReadOnlyList<string> layerIds,
        double hitHalfSizePx,
        int throttleMs)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(layerIds);
        ArgumentOutOfRangeException.ThrowIfNegative(hitHalfSizePx);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(throttleMs);

        var callback = new CallbackHandler(
            _jsModule,
            JsContainerId,
            MapEventNames.MouseMove,
            handler,
            typeof(MapMouseEvent),
            typedInvoker: CallbackHandler.CreateTypedInvoker<MapMouseEvent>(handler));
        var reference = DotNetObjectReference.Create(callback);
        var listenerId = await InvokeMapJsAsync<string>(
            "onFeatureHover",
            JsContainerId,
            reference,
            layerIds,
            hitHalfSizePx,
            throttleMs);
        callback.Attach(reference, listenerId, id => _listeners.TryRemove(id, out _));
        _listeners[listenerId] = callback;

        return new Listener(callback);
    }

    private async Task<Listener> AddOnceListenerInternal<T>(string eventName, Delegate handler, object? layer = null, int? throttleMs = null)
    {
        var callback = new CallbackHandler(
            _jsModule,
            JsContainerId,
            eventName,
            handler,
            typeof(T),
            typedInvoker: CallbackHandler.CreateTypedInvoker<T>(handler));
        var reference = DotNetObjectReference.Create(callback);
        var listenerId = await InvokeMapJsAsync<string>("once", JsContainerId, eventName, reference, layer, throttleMs);
        callback.Attach(reference, listenerId, id => _listeners.TryRemove(id, out _));
        _listeners[listenerId] = callback;

        return new Listener(callback);
    }

    public Task<Listener> AddOnceListener<T>(string eventName, Action<T> handler, object? layer = null, int? throttleMs = null) =>
        AddOnceListenerInternal<T>(eventName, handler, layer, throttleMs);

    public Task<Listener> AddOnceAsyncListener<T>(string eventName, Func<T, Task> handler, object? layer = null, int? throttleMs = null) =>
        AddOnceListenerInternal<T>(eventName, handler, layer, throttleMs);

    public Task<Listener> AddOnceListener<T>(string eventName, Action<T> handler, int? throttleMs, params string[] layerIds) =>
        AddOnceListenerInternal<T>(eventName, handler, layerIds.Length > 0 ? layerIds : null, throttleMs);

    public Task<Listener> AddOnceAsyncListener<T>(string eventName, Func<T, Task> handler, int? throttleMs, params string[] layerIds) =>
        AddOnceListenerInternal<T>(eventName, handler, layerIds.Length > 0 ? layerIds : null, throttleMs);

    /// <summary>
    /// Removes the event listeners registered on this map, optionally filtered by event name.
    /// Marker and popup listeners are not affected: remove them with <see cref="MapMarker.RemoveAsync"/>
    /// or <see cref="MapPopup.RemoveAsync"/>.
    /// </summary>
    public async ValueTask RemoveAllListeners(string? eventName = null)
    {
        var toRemove = _listeners
            .Where(pair => pair.Value.IsMapScoped && (eventName is null || pair.Value.EventType == eventName))
            .Select(pair => pair.Value)
            .ToList();

        foreach (var callback in toRemove)
        {
            await callback.RemoveAsync();
        }
    }

    /// <summary>
    /// Registers a synchronous click event listener for the map or specific layer(s).
    /// </summary>
    public Task<Listener> OnClick(string? layerId, Action<MapMouseEvent> handler) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.Click, handler, layerId);

    public Task<Listener> OnClick(string? layerId, Func<MapMouseEvent, Task> handler) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.Click, handler, layerId);

    public Task<Listener> OnClick(Action<MapMouseEvent> handler, params string[] layerIds) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.Click, handler, layerIds.Length > 0 ? layerIds : null);

    public Task<Listener> OnClick(Func<MapMouseEvent, Task> handler, params string[] layerIds) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.Click, handler, layerIds.Length > 0 ? layerIds : null);

    public Task<Listener> OnZoomChange(Action<MapEvent> handler) =>
        AddListener(MapEventNames.Zoom, handler);

    public Task<Listener> OnZoomChange(Func<MapEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.Zoom, handler);

    public Task<Listener> OnMoveEnd(Action<MapMoveEvent> handler) =>
        AddListener(MapEventNames.MoveEnd, handler);

    public Task<Listener> OnMoveEnd(Func<MapMoveEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.MoveEnd, handler);

    public Task<Listener> OnIdle(Action<MapEvent> handler) =>
        AddListener(MapEventNames.Idle, handler);

    public Task<Listener> OnIdle(Func<MapEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.Idle, handler);

    public Task<Listener> OnMouseMove(string? layerId, Action<MapMouseEvent> handler) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.MouseMove, handler, layerId);

    public Task<Listener> OnMouseMove(string? layerId, Func<MapMouseEvent, Task> handler) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.MouseMove, handler, layerId);

    public Task<Listener> OnMouseMove(Action<MapMouseEvent> handler, int throttleMs, string? layerId = null) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.MouseMove, handler, layerId, throttleMs);

    public Task<Listener> OnMouseMove(Func<MapMouseEvent, Task> handler, int throttleMs, string? layerId = null) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.MouseMove, handler, layerId, throttleMs);

    public Task<Listener> OnMouseMove(Action<MapMouseEvent> handler, params string[] layerIds) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.MouseMove, handler, layerIds.Length > 0 ? layerIds : null);

    public Task<Listener> OnMouseMove(Func<MapMouseEvent, Task> handler, params string[] layerIds) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.MouseMove, handler, layerIds.Length > 0 ? layerIds : null);

    public Task<Listener> OnData(Action<MapDataEvent> handler) =>
        AddListener(MapEventNames.Data, handler);

    public Task<Listener> OnData(Func<MapDataEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.Data, handler);

    public Task<Listener> OnSourceData(Action<MapDataEvent> handler) =>
        AddListener(MapEventNames.SourceData, handler);

    public Task<Listener> OnSourceData(Func<MapDataEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.SourceData, handler);

    public Task<Listener> OnError(Action<MapErrorEvent> handler) =>
        AddListener(MapEventNames.Error, handler);

    public Task<Listener> OnError(Func<MapErrorEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.Error, handler);

    public Task<Listener> OnTouchStart(string? layerId, Action<MapTouchEvent> handler) =>
        AddListenerInternal<MapTouchEvent>(MapEventNames.TouchStart, handler, layerId);

    public Task<Listener> OnTouchStart(string? layerId, Func<MapTouchEvent, Task> handler) =>
        AddListenerInternal<MapTouchEvent>(MapEventNames.TouchStart, handler, layerId);

    public Task<Listener> OnTouchStart(Action<MapTouchEvent> handler, params string[] layerIds) =>
        AddListenerInternal<MapTouchEvent>(MapEventNames.TouchStart, handler, layerIds.Length > 0 ? layerIds : null);

    public Task<Listener> OnTouchEnd(string? layerId, Action<MapTouchEvent> handler) =>
        AddListenerInternal<MapTouchEvent>(MapEventNames.TouchEnd, handler, layerId);

    public Task<Listener> OnTouchEnd(string? layerId, Func<MapTouchEvent, Task> handler) =>
        AddListenerInternal<MapTouchEvent>(MapEventNames.TouchEnd, handler, layerId);

    public Task<Listener> OnTouchMove(string? layerId, Action<MapTouchEvent> handler) =>
        AddListenerInternal<MapTouchEvent>(MapEventNames.TouchMove, handler, layerId);

    public Task<Listener> OnTouchMove(string? layerId, Func<MapTouchEvent, Task> handler) =>
        AddListenerInternal<MapTouchEvent>(MapEventNames.TouchMove, handler, layerId);

    public Task<Listener> OnTouchCancel(Action<MapTouchEvent> handler) =>
        AddListener(MapEventNames.TouchCancel, handler);

    public Task<Listener> OnTouchCancel(Func<MapTouchEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.TouchCancel, handler);

    public Task<Listener> OnWheel(Action<MapWheelEvent> handler) =>
        AddListener(MapEventNames.Wheel, handler);

    public Task<Listener> OnWheel(Func<MapWheelEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.Wheel, handler);

    public Task<Listener> OnRender(Action<MapEvent> handler) =>
        AddListener(MapEventNames.Render, handler);

    public Task<Listener> OnRender(Func<MapEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.Render, handler);

    /// <summary>
    /// Observes unresolved missing style images. In MapLibre GL JS v6+, calling <c>AddImage</c>
    /// from this handler no longer resolves the in-flight request вЂ” use
    /// <see cref="SetMissingStyleImageResolver"/> to supply images.
    /// </summary>
    public Task<Listener> OnStyleImageMissing(Action<MapStyleImageMissingEvent> handler) =>
        AddListener(MapEventNames.StyleImageMissing, handler);

    /// <inheritdoc cref="OnStyleImageMissing(Action{MapStyleImageMissingEvent})"/>
    public Task<Listener> OnStyleImageMissing(Func<MapStyleImageMissingEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.StyleImageMissing, handler);

    public Task<Listener> OnDragStart(Action<MapEvent> handler) =>
        AddListener(MapEventNames.DragStart, handler);

    public Task<Listener> OnDragStart(Func<MapEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.DragStart, handler);

    public Task<Listener> OnDrag(Action<MapEvent> handler) =>
        AddListener(MapEventNames.Drag, handler);

    public Task<Listener> OnDrag(Func<MapEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.Drag, handler);

    public Task<Listener> OnDragEnd(Action<MapEvent> handler) =>
        AddListener(MapEventNames.DragEnd, handler);

    public Task<Listener> OnDragEnd(Func<MapEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.DragEnd, handler);

    public Task<Listener> OnCooperativeGesturePrevented(Action<MapCooperativeGestureEvent> handler) =>
        AddListener(MapEventNames.CooperativeGesturePrevented, handler);

    public Task<Listener> OnCooperativeGesturePrevented(Func<MapCooperativeGestureEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.CooperativeGesturePrevented, handler);

    public Task<Listener> OnProjectionTransition(Action<MapProjectionEvent> handler) =>
        AddListener(MapEventNames.ProjectionTransition, handler);

    public Task<Listener> OnProjectionTransition(Func<MapProjectionEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.ProjectionTransition, handler);

    public Task<Listener> OnTerrain(Action<MapTerrainEvent> handler) =>
        AddListener(MapEventNames.Terrain, handler);

    public Task<Listener> OnTerrain(Func<MapTerrainEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.Terrain, handler);

    public Task<Listener> OnSourceDataAbort(Action<MapDataEvent> handler) =>
        AddListener(MapEventNames.SourceDataAbort, handler);

    public Task<Listener> OnSourceDataAbort(Func<MapDataEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.SourceDataAbort, handler);

    public Task<Listener> OnStyleLoadListener(Action<MapEvent> handler) =>
        AddListener(MapEventNames.StyleLoad, handler);

    public Task<Listener> OnStyleLoadListener(Func<MapEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.StyleLoad, handler);

    public Task<Listener> OnContextMenu(string? layerId, Action<MapMouseEvent> handler) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.ContextMenu, handler, layerId);

    public Task<Listener> OnContextMenu(string? layerId, Func<MapMouseEvent, Task> handler) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.ContextMenu, handler, layerId);

    public Task<Listener> OnDblClick(string? layerId, Action<MapMouseEvent> handler) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.DblClick, handler, layerId);

    public Task<Listener> OnDblClick(string? layerId, Func<MapMouseEvent, Task> handler) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.DblClick, handler, layerId);

    public Task<Listener> OnMouseDown(string? layerId, Action<MapMouseEvent> handler) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.MouseDown, handler, layerId);

    public Task<Listener> OnMouseDown(string? layerId, Func<MapMouseEvent, Task> handler) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.MouseDown, handler, layerId);

    public Task<Listener> OnMouseUp(string? layerId, Action<MapMouseEvent> handler) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.MouseUp, handler, layerId);

    public Task<Listener> OnMouseUp(string? layerId, Func<MapMouseEvent, Task> handler) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.MouseUp, handler, layerId);

    public Task<Listener> OnMouseEnter(string? layerId, Action<MapMouseEvent> handler) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.MouseEnter, handler, layerId);

    public Task<Listener> OnMouseEnter(string? layerId, Func<MapMouseEvent, Task> handler) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.MouseEnter, handler, layerId);

    public Task<Listener> OnMouseLeave(string? layerId, Action<MapMouseEvent> handler) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.MouseLeave, handler, layerId);

    public Task<Listener> OnMouseLeave(string? layerId, Func<MapMouseEvent, Task> handler) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.MouseLeave, handler, layerId);

    public Task<Listener> OnMouseOver(string? layerId, Action<MapMouseEvent> handler) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.MouseOver, handler, layerId);

    public Task<Listener> OnMouseOver(string? layerId, Func<MapMouseEvent, Task> handler) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.MouseOver, handler, layerId);

    public Task<Listener> OnMouseOut(string? layerId, Action<MapMouseEvent> handler) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.MouseOut, handler, layerId);

    public Task<Listener> OnMouseOut(string? layerId, Func<MapMouseEvent, Task> handler) =>
        AddListenerInternal<MapMouseEvent>(MapEventNames.MouseOut, handler, layerId);

    public Task<Listener> OnMoveStart(Action<MapMoveEvent> handler) =>
        AddListener(MapEventNames.MoveStart, handler);

    public Task<Listener> OnMoveStart(Func<MapMoveEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.MoveStart, handler);

    public Task<Listener> OnMove(Action<MapMoveEvent> handler) =>
        AddListener(MapEventNames.Move, handler);

    public Task<Listener> OnMove(Func<MapMoveEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.Move, handler);

    public Task<Listener> OnZoomStart(Action<MapEvent> handler) =>
        AddListener(MapEventNames.ZoomStart, handler);

    public Task<Listener> OnZoomStart(Func<MapEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.ZoomStart, handler);

    public Task<Listener> OnZoomEnd(Action<MapEvent> handler) =>
        AddListener(MapEventNames.ZoomEnd, handler);

    public Task<Listener> OnZoomEnd(Func<MapEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.ZoomEnd, handler);

    public Task<Listener> OnRotateStart(Action<MapEvent> handler) =>
        AddListener(MapEventNames.RotateStart, handler);

    public Task<Listener> OnRotateStart(Func<MapEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.RotateStart, handler);

    public Task<Listener> OnRotate(Action<MapEvent> handler) =>
        AddListener(MapEventNames.Rotate, handler);

    public Task<Listener> OnRotate(Func<MapEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.Rotate, handler);

    public Task<Listener> OnRotateEnd(Action<MapEvent> handler) =>
        AddListener(MapEventNames.RotateEnd, handler);

    public Task<Listener> OnRotateEnd(Func<MapEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.RotateEnd, handler);

    public Task<Listener> OnPitchStart(Action<MapEvent> handler) =>
        AddListener(MapEventNames.PitchStart, handler);

    public Task<Listener> OnPitchStart(Func<MapEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.PitchStart, handler);

    public Task<Listener> OnPitch(Action<MapEvent> handler) =>
        AddListener(MapEventNames.Pitch, handler);

    public Task<Listener> OnPitch(Func<MapEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.Pitch, handler);

    public Task<Listener> OnPitchEnd(Action<MapEvent> handler) =>
        AddListener(MapEventNames.PitchEnd, handler);

    public Task<Listener> OnPitchEnd(Func<MapEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.PitchEnd, handler);

    public Task<Listener> OnRollStart(Action<MapEvent> handler) =>
        AddListener(MapEventNames.RollStart, handler);

    public Task<Listener> OnRollStart(Func<MapEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.RollStart, handler);

    public Task<Listener> OnRoll(Action<MapEvent> handler) =>
        AddListener(MapEventNames.Roll, handler);

    public Task<Listener> OnRoll(Func<MapEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.Roll, handler);

    public Task<Listener> OnRollEnd(Action<MapEvent> handler) =>
        AddListener(MapEventNames.RollEnd, handler);

    public Task<Listener> OnRollEnd(Func<MapEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.RollEnd, handler);

    public Task<Listener> OnStyleData(Action<MapDataEvent> handler) =>
        AddListener(MapEventNames.StyleData, handler);

    public Task<Listener> OnStyleData(Func<MapDataEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.StyleData, handler);

    public Task<Listener> OnStyleDataLoading(Action<MapDataEvent> handler) =>
        AddListener(MapEventNames.StyleDataLoading, handler);

    public Task<Listener> OnStyleDataLoading(Func<MapDataEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.StyleDataLoading, handler);

    public Task<Listener> OnSourceDataLoading(Action<MapDataEvent> handler) =>
        AddListener(MapEventNames.SourceDataLoading, handler);

    public Task<Listener> OnSourceDataLoading(Func<MapDataEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.SourceDataLoading, handler);

    public Task<Listener> OnDataLoading(Action<MapDataEvent> handler) =>
        AddListener(MapEventNames.DataLoading, handler);

    public Task<Listener> OnDataLoading(Func<MapDataEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.DataLoading, handler);

    public Task<Listener> OnDataAbort(Action<MapDataEvent> handler) =>
        AddListener(MapEventNames.DataAbort, handler);

    public Task<Listener> OnDataAbort(Func<MapDataEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.DataAbort, handler);

    public Task<Listener> OnBoxZoomStart(Action<MapZoomEvent> handler) =>
        AddListener(MapEventNames.BoxZoomStart, handler);

    public Task<Listener> OnBoxZoomStart(Func<MapZoomEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.BoxZoomStart, handler);

    public Task<Listener> OnBoxZoomEnd(Action<MapZoomEvent> handler) =>
        AddListener(MapEventNames.BoxZoomEnd, handler);

    public Task<Listener> OnBoxZoomEnd(Func<MapZoomEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.BoxZoomEnd, handler);

    public Task<Listener> OnBoxZoomCancel(Action<MapZoomEvent> handler) =>
        AddListener(MapEventNames.BoxZoomCancel, handler);

    public Task<Listener> OnBoxZoomCancel(Func<MapZoomEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.BoxZoomCancel, handler);

    public Task<Listener> OnWebGlContextLost(Action<MapContextEvent> handler) =>
        AddListener(MapEventNames.WebGlContextLost, handler);

    public Task<Listener> OnWebGlContextLost(Func<MapContextEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.WebGlContextLost, handler);

    public Task<Listener> OnWebGlContextRestored(Action<MapContextEvent> handler) =>
        AddListener(MapEventNames.WebGlContextRestored, handler);

    public Task<Listener> OnWebGlContextRestored(Func<MapContextEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.WebGlContextRestored, handler);

    public Task<Listener> OnResize(Action<MapEvent> handler) =>
        AddListener(MapEventNames.Resize, handler);

    public Task<Listener> OnResize(Func<MapEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.Resize, handler);

    public Task<Listener> OnRemove(Action<MapEvent> handler) =>
        AddListener(MapEventNames.Remove, handler);

    public Task<Listener> OnRemove(Func<MapEvent, Task> handler) =>
        AddAsyncListener(MapEventNames.Remove, handler);
    #endregion

    #region Methods

    /// <summary>
    /// Adds a control to the map instance based on the specified control type and options.
    /// </summary>
    /// <param name="controlType">The type of control to be added to the map.</param>
    /// <param name="position">Optional position on the map to add the control to.</param>
    /// <param name="options">
    /// Optional, control-specific constructor options (e.g. <c>new { customAttribution = "..." }</c> for
    /// <see cref="ControlType.AttributionControl"/>, or <c>new { showCompass = false }</c> for
    /// <see cref="ControlType.NavigationControl"/>) - passed straight through to that control's own JS
    /// constructor.
    /// </param>
    /// <returns>
    /// A handle to the created control, usable with <see cref="HasControl"/>/<see cref="RemoveControl"/> -
    /// or <c>null</c> if a bulk transaction is in progress (the control doesn't exist yet until
    /// <see cref="Commit"/> runs, so there's nothing to return a handle to).
    /// </returns>
    public async ValueTask<IJSObjectReference?> AddControl(ControlType controlType, ControlPosition? position = null, object? options = null)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("addControl", controlType.ToString(), position, options);
            return null;
        }

        return await InvokeMapJsAsync<IJSObjectReference>("addControl", JsContainerId, controlType.ToString(), position, options);
    }

    /// <summary>
    /// Shows the tile boundaries for debug purposes.
    /// </summary>
    public async ValueTask ShowTileBoundaries(bool shouldShowTileBoundaries)
    {
        await InvokeMapJsVoidAsync("showTileBoundaries", JsContainerId, shouldShowTileBoundaries);
    }

    /// <summary>
    /// Shows symbol collision boxes for debug purposes.
    /// </summary>
    public async ValueTask ShowCollisionBoxes(bool shouldShowCollisionBoxes) =>
        await InvokeMapJsVoidAsync("showCollisionBoxes", JsContainerId, shouldShowCollisionBoxes);

    /// <summary>
    /// Shows the overdraw inspector for debug purposes.
    /// </summary>
    public async ValueTask ShowOverdrawInspector(bool shouldShowOverdrawInspector) =>
        await InvokeMapJsVoidAsync("showOverdrawInspector", JsContainerId, shouldShowOverdrawInspector);

    /// <summary>
    /// Shows the map padding for debug purposes.
    /// </summary>
    public async ValueTask ShowPadding(bool shouldShowPadding) =>
        await InvokeMapJsVoidAsync("showPadding", JsContainerId, shouldShowPadding);

    /// <summary>
    /// Shows source vertices for debug purposes.
    /// </summary>
    public async ValueTask ShowVertices(bool shouldShowVertices) =>
        await InvokeMapJsVoidAsync("showVertices", JsContainerId, shouldShowVertices);

    /// <summary>
    /// Enables continuous repainting, the <c>map.repaint</c> flag used for performance analysis.
    /// </summary>
    public async ValueTask SetContinuousRepaint(bool enabled) =>
        await InvokeMapJsVoidAsync("setContinuousRepaint", JsContainerId, enabled);

    /// <summary>
    /// Adds a fullscreen control. Pass <see cref="FullscreenControlOptions"/> for <c>pseudo</c> / container.
    /// </summary>
    /// <returns>A handle to the control, or <c>null</c> while a bulk transaction is in progress (the control is created on <see cref="Commit"/>).</returns>
    public async ValueTask<IJSObjectReference?> AddFullscreenControl(FullscreenControlOptions? options = null, ControlPosition? position = null)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("addControl", ControlType.FullscreenControl.ToString(), position, options);
            return null;
        }

        return await InvokeMapJsAsync<IJSObjectReference>(
            "addControl", JsContainerId, ControlType.FullscreenControl.ToString(), position, options);
    }

    /// <summary>
    /// Adds a geolocate control to the given map container.
    /// </summary>
    /// <returns>A handle to the control, or <c>null</c> while a bulk transaction is in progress (the control is created on <see cref="Commit"/>).</returns>
    public async ValueTask<IJSObjectReference?> AddGeolocateControl(GeolocateControlOptions options, ControlPosition? position = null)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("addGeolocateControl", options, position);
            return null;
        }

        return await InvokeMapJsAsync<IJSObjectReference>("addGeolocateControl", JsContainerId, options, position);
    }

    /// <summary>
    /// Adds a navigation control to the given map container.
    /// </summary>
    /// <returns>A handle to the control, or <c>null</c> while a bulk transaction is in progress (the control is created on <see cref="Commit"/>).</returns>
    public async ValueTask<IJSObjectReference?> AddNavigationControl(NavigationControlOptions options, ControlPosition? position = null)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("addNavigationControl", options, position);
            return null;
        }

        return await InvokeMapJsAsync<IJSObjectReference>("addNavigationControl", JsContainerId, options, position);
    }

    /// <summary>
    /// Adds a scale control to the given map container.
    /// </summary>
    /// <returns>A handle to the control, or <c>null</c> while a bulk transaction is in progress (the control is created on <see cref="Commit"/>).</returns>
    public async ValueTask<IJSObjectReference?> AddScaleControl(ScaleControlOptions options, ControlPosition? position = null)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("addScaleControl", options, position);
            return null;
        }

        return await InvokeMapJsAsync<IJSObjectReference>("addScaleControl", JsContainerId, options, position);
    }

    /// <summary>
    /// Adds an attribution control.
    /// </summary>
    /// <returns>A handle to the control, or <c>null</c> while a bulk transaction is in progress (the control is created on <see cref="Commit"/>).</returns>
    public async ValueTask<IJSObjectReference?> AddAttributionControl(AttributionControlOptions? options = null, ControlPosition? position = null)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("addControl", ControlType.AttributionControl.ToString(), position, options);
            return null;
        }

        return await InvokeMapJsAsync<IJSObjectReference>(
            "addControl", JsContainerId, ControlType.AttributionControl.ToString(), position, options);
    }

    /// <summary>
    /// Adds a MapLibre logo control.
    /// </summary>
    /// <returns>A handle to the control, or <c>null</c> while a bulk transaction is in progress (the control is created on <see cref="Commit"/>).</returns>
    public async ValueTask<IJSObjectReference?> AddLogoControl(LogoControlOptions? options = null, ControlPosition? position = null)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("addControl", ControlType.LogoControl.ToString(), position, options);
            return null;
        }

        return await InvokeMapJsAsync<IJSObjectReference>(
            "addControl", JsContainerId, ControlType.LogoControl.ToString(), position, options);
    }

    /// <summary>
    /// Adds a terrain toggle control. Options match <see cref="TerrainSpecification"/>.
    /// </summary>
    /// <returns>A handle to the control, or <c>null</c> while a bulk transaction is in progress (the control is created on <see cref="Commit"/>).</returns>
    public async ValueTask<IJSObjectReference?> AddTerrainControl(TerrainSpecification options, ControlPosition? position = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("addControl", ControlType.TerrainControl.ToString(), position, options);
            return null;
        }

        return await InvokeMapJsAsync<IJSObjectReference>(
            "addControl", JsContainerId, ControlType.TerrainControl.ToString(), position, options);
    }

    /// <summary>
    /// Adds a globe / mercator projection toggle control.
    /// </summary>
    /// <returns>A handle to the control, or <c>null</c> while a bulk transaction is in progress (the control is created on <see cref="Commit"/>).</returns>
    public async ValueTask<IJSObjectReference?> AddGlobeControl(ControlPosition? position = null)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("addControl", ControlType.GlobeControl.ToString(), position, null);
            return null;
        }

        return await InvokeMapJsAsync<IJSObjectReference>(
            "addControl", JsContainerId, ControlType.GlobeControl.ToString(), position, null);
    }

    /// <summary>
    /// Updates the unit of the scale control.
    /// </summary>
    /// <param name="unit">The unit to set ("metric", "imperial", or "nautical").</param>
    public async ValueTask SetScaleControlUnit(string unit)
    {
        await InvokeMapJsVoidAsync("setScaleControlUnit", JsContainerId, unit);
    }

    /// <summary>
    /// Adds an image to the map for use in styling or layer configuration.
    /// Supports PNG/JPEG/WebP via MapLibre <c>loadImage</c> and SVG via HTMLImageElement fallback.
    /// </summary>
    /// <param name="id">The unique identifier for the image to be added to the map.</param>
    /// <param name="url">The URL pointing to the image resource to be added.</param>
    /// <param name="options">Optional parameters to configure the image, such as pixel ratio or content layout.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    public async ValueTask AddImage(string id, string url, StyleImageMetadata? options = null)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("addImage", id, url, options);
            return;
        }
        await InvokeMapJsVoidAsync("addImage", JsContainerId, id, url, options);
    }

    /// <summary>
    /// Returns the subset of <paramref name="ids"/> that currently exist as style images.
    /// </summary>
    public async ValueTask<string[]> WhichImagesExist(IReadOnlyList<string> ids) =>
        await InvokeMapJsAsync<string[]>("whichImagesExist", JsContainerId, ids);

    /// <summary>
    /// Loads and adds only images that are missing from the style.
    /// </summary>
    /// <returns>Ids that were newly added.</returns>
    public async ValueTask<string[]> EnsureImages(IReadOnlyList<StyleImageSpec> images)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("ensureImages", images);
            return [];
        }

        return await InvokeMapJsAsync<string[]>("ensureImages", JsContainerId, images);
    }

    /// <summary>
    /// Adds a layer to the MapLibre map with the specified properties and an optional position before another layer.
    /// </summary>
    /// <param name="layer">The layer to be added, defining the rendering and customization options.</param>
    /// <param name="beforeId">An optional layer ID indicating the position before which the new layer should be added. If null, the layer is added to the end.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    public async ValueTask AddLayer(Layer layer, string? beforeId = null)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("addLayer", layer, beforeId);
            return;
        }
        await InvokeMapJsVoidAsync("addLayer", JsContainerId, layer, beforeId);
    }

    /// <summary>
    /// Adds a layer when missing; otherwise updates zoom range and optional order.
    /// </summary>
    public async ValueTask EnsureLayer(Layer layer, string? beforeId = null)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("ensureLayer", layer, beforeId);
            return;
        }

        await InvokeMapJsVoidAsync("ensureLayer", JsContainerId, layer, beforeId);
    }

    /// <summary>
    /// Adds a layer described by its MapLibre style specification as-is.
    /// </summary>
    /// <remarks>
    /// MapLibre GL JS takes a plain object, so a caller that already owns the style JSON
    /// (a style definition, a server template) does not have to model it in C# first. The
    /// object is forwarded verbatim; no property is translated, dropped or defaulted.
    /// </remarks>
    /// <param name="layer">The layer specification (<c>id</c>, <c>type</c>, <c>source</c>, <c>paint</c>, <c>layout</c>, <c>filter</c>, …).</param>
    /// <param name="beforeId">An optional layer ID indicating the position before which the new layer should be added.</param>
    public async ValueTask AddLayer(JsonObject layer, string? beforeId = null)
    {
        ArgumentNullException.ThrowIfNull(layer);
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("addLayer", layer, beforeId);
            return;
        }
        await InvokeMapJsVoidAsync("addLayer", JsContainerId, layer, beforeId);
    }

    /// <summary>
    /// Adds a layer specification when missing; otherwise refreshes zoom, filter, layout, paint and order.
    /// </summary>
    /// <remarks>Same contract as <see cref="EnsureLayer(Layer, string?)"/>, for a caller that owns the style JSON.</remarks>
    public async ValueTask EnsureLayer(JsonObject layer, string? beforeId = null)
    {
        ArgumentNullException.ThrowIfNull(layer);
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("ensureLayer", layer, beforeId);
            return;
        }
        await InvokeMapJsVoidAsync("ensureLayer", JsContainerId, layer, beforeId);
    }

    /// <summary>
    /// Adds a source to the map with the specified identifier and source object.
    /// </summary>
    /// <param name="id">A unique identifier for the source.</param>
    /// <param name="source">The source object to add to the map, implementing the <see cref="ISource"/> interface.</param>
    /// <returns>A task that represents the asynchronous operation of adding the source.</returns>
    public async ValueTask AddSource(string id, ISource source)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("addSource", id, source);
            return;
        }
        await InvokeMapJsVoidAsync("addSource", JsContainerId, id, source);
    }

    /// <summary>
    /// Applies GeoJSON data to an existing source and waits until MapLibre finishes processing
    /// (<c>setData</c> Promise in MapLibre GL JS 6+).
    /// </summary>
    public async ValueTask SetSourceData(string id, GeoJsonSource source)
    {
        if (_bulkTransaction is not null)
        {
            source.Data.Switch( 
                feature =>  _bulkTransaction.Add("setSourceData", id, feature), 
                str => _bulkTransaction.Add("setSourceData", id, str));
            return;
        }
        await source.Data.Match(
            feature => InvokeMapJsVoidAsync("setSourceData", JsContainerId, id, feature),
            str => InvokeMapJsVoidAsync("setSourceData", JsContainerId, id, str));
    }

    /// <inheritdoc cref="SetSourceData(string, GeoJsonSource)"/>
    public ValueTask SetSourceDataAsync(string id, GeoJsonSource source) =>
        SetSourceData(id, source);

    /// <summary>
    /// Applies GeoJSON from a JSON string and waits until MapLibre finishes processing.
    /// </summary>
    public async ValueTask SetSourceDataAsJson(string id, string data)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("setSourceDataAsJson", id, data);
            return;
        }

        await InvokeMapJsVoidAsync("setSourceDataAsJson", JsContainerId, id, data);
    }

    /// <inheritdoc cref="SetSourceDataAsJson(string, string)"/>
    public ValueTask SetSourceDataAsJsonAsync(string id, string data) =>
        SetSourceDataAsJson(id, data);

    /// <summary>
    /// Updates tile URLs for an existing raster or vector tile source without removing dependent layers.
    /// </summary>
    /// <param name="id">The source id.</param>
    /// <param name="tiles">The new tile URL templates.</param>
    public async ValueTask SetSourceTiles(string id, IReadOnlyList<string> tiles)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("setSourceTiles", id, tiles);
            return;
        }

        await InvokeMapJsVoidAsync("setSourceTiles", JsContainerId, id, tiles);
    }

    /// <summary>
    /// Adds a tile source via <c>map.addSource</c> when missing.
    /// If <c>tiles</c>, <c>url</c>, <c>bounds</c>, <c>minzoom</c>, <c>maxzoom</c>, or <c>tileSize</c>
    /// changed, recreates the source with <c>removeLayer</c> / <c>removeSource</c> / <c>addSource</c> / <c>addLayer</c>.
    /// Native <c>setTiles</c> does not invalidate the worker tile cache, so PMTiles timeline
    /// frames would keep showing the first archive.
    /// </summary>
    /// <returns><c>"added"</c> or <c>"updated"</c>.</returns>
    public async ValueTask<string> UpsertTileSource(string id, ISource source)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("upsertTileSource", id, source);
            return "queued";
        }

        return await InvokeMapJsAsync<string>("upsertTileSource", JsContainerId, id, source);
    }

    /// <summary>
    /// Applies an incremental diff to an existing GeoJSON source and waits until processing completes.
    /// Requires every feature in the source to have a unique id (or <c>promoteId</c> on the source).
    /// </summary>
    /// <param name="id">The GeoJSON source id.</param>
    /// <param name="diff">The diff to apply (remove, add, update).</param>
    public async ValueTask UpdateSourceData(string id, GeoJsonSourceDiff diff)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("updateSourceData", id, diff);
            return;
        }

        await InvokeMapJsVoidAsync("updateSourceData", JsContainerId, id, diff);
    }

    /// <inheritdoc cref="UpdateSourceData(string, GeoJsonSourceDiff)"/>
    /// <remarks>
    /// The token is checked before the update is queued or sent. Once the update has reached the map it is not
    /// rolled back: MapLibre applies source diffs synchronously in the browser.
    /// </remarks>
    public async ValueTask UpdateSourceDataAsync(string id, GeoJsonSourceDiff diff, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("updateSourceData", id, diff);
            return;
        }

        await InvokeMapJsVoidAsync("updateSourceData", JsContainerId, id, diff);
    }

    /// <summary>
    /// Adds a sprite to the map using the specified sprite id, URL, and optional configuration.
    /// </summary>
    /// <param name="id">The unique identifier for the sprite to be added.</param>
    /// <param name="url">The URL of the sprite image to be loaded.</param>
    /// <param name="options">Optional parameters to configure the sprite.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    public async ValueTask AddSprite(string id, string url, StyleSetterOptions? options = null)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("addSprite", id, url, options);
            return;
        }
        await InvokeMapJsVoidAsync("addSprite", JsContainerId, id, url, options);
    }

    /// <summary>
    /// Determines whether all map tiles have been fully loaded.
    /// </summary>
    /// <returns>A task that resolves to a boolean indicating whether the tiles are completely loaded.</returns>
    public async ValueTask<bool> AreTilesLoaded()
    {
        return await InvokeMapJsAsync<bool>("areTilesLoaded", JsContainerId);
    }

    /// <summary>
    /// Calculates and returns camera options based on the provided longitude and latitude coordinates,
    /// altitude, and rotation parameters including bearing, pitch, and optional roll.
    /// </summary>
    /// <param name="cameraLngLat">The geographic longitude and latitude coordinates of the camera.</param>
    /// <param name="cameraAltitude">The altitude of the camera in meters.</param>
    /// <param name="bearing">The compass direction that the camera is facing, in degrees.</param>
    /// <param name="pitch">The tilt of the camera, in degrees from the horizontal plane.</param>
    /// <param name="roll">Optional roll angle of the camera, in degrees (rotation along the view vector).</param>
    /// <returns>A <see cref="CameraOptions"/> object containing the calculated camera options, including position, zoom, and rotation.</returns>
    public async ValueTask<CameraOptions> CalculateCameraOptionsFromCameraLngLatAltRotation(LngLat cameraLngLat,
        double cameraAltitude, double bearing, double pitch, double? roll = null)
    {
        return await InvokeMapJsAsync<CameraOptions>(
            "calculateCameraOptionsFromCameraLngLatAltRotation",
            JsContainerId, cameraLngLat, cameraAltitude, bearing, pitch, roll);
    }

    /// <summary>
    /// Calculates the camera options to transition from one location to another, considering their respective altitudes.
    /// </summary>
    /// <param name="from">The starting geographical coordinates.</param>
    /// <param name="altitudeFrom">The altitude at the starting location.</param>
    /// <param name="to">The destination geographical coordinates.</param>
    /// <param name="altitudeTo">The altitude at the destination location. This parameter is optional.</param>
    /// <returns>A task representing the asynchronous operation that provides the calculated CameraOptions.</returns>
    public async ValueTask<CameraOptions> CalculateCameraOptionsFromTo(LngLat from, double altitudeFrom, LngLat to,
        double? altitudeTo = null) =>
        await InvokeMapJsAsync<CameraOptions>("calculateCameraOptionsFromTo", JsContainerId, from, altitudeFrom,
            to, altitudeTo);

    /// <summary>
    /// Computes the required center, zoom, and bearing to fit the specified bounding box within the viewport.
    /// </summary>
    /// <param name="bounds">The geographical bounding box to be fitted.</param>
    /// <param name="options">Optional parameters to customize the calculation.</param>
    /// <returns>A task that represents the asynchronous operation, containing the resulting center, zoom, and bearing.</returns>
    public async ValueTask<CenterZoomBearing> CameraForBounds(LngLatBounds bounds, CameraForBoundsOptions? options = null) =>
        await InvokeMapJsAsync<CenterZoomBearing>("cameraForBounds", JsContainerId, bounds, options);

    /// <summary>
    /// Calculates the camera options that place a geographic anchor at a screen position without
    /// moving the map (MapLibre 6.11+).
    /// </summary>
    /// <param name="options">The anchor location, screen point, and optional zoom.</param>
    /// <returns>A task that resolves to the calculated <see cref="CameraOptions"/>.</returns>
    public async ValueTask<CameraOptions> CalculateAnchoredCameraOptions(AnchoredCameraOptions options) =>
        await InvokeMapJsAsync<CameraOptions>("calculateAnchoredCameraOptions", JsContainerId, options);

    /// <summary>
    /// Smoothly transitions the camera's view to the specified target, animating parameters such as
    /// center, zoom, bearing, pitch, roll, and padding. Any unspecified parameters will retain their current values.
    /// </summary>
    /// <remarks>
    /// The transition is animated unless the user has enabled the "reduced motion" accessibility feature
    /// in their operating system. This can be overridden by including <c>essential: true</c> in the options.
    /// </remarks>
    /// <param name="options">
    /// The options describing the destination and animation behavior. Accepts both camera and animation-related properties.
    /// </param>
    /// <param name="eventData">
    /// Additional data to be included in events triggered during the transition (e.g., move, zoom, rotate events).
    /// </param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    public async ValueTask EaseTo(EaseToOptions options, object? eventData = null) =>
        await InvokeMapJsVoidAsync("easeTo", JsContainerId, options, eventData);

    /// <summary>
    /// Pans and zooms the map to contain its visible area within the specified geographical bounds. This function will also reset the map's bearing to 0 if bearing is nonzero.
    /// </summary>
    /// <param name="bounds">The geographical bounds to fit within the viewport.</param>
    /// <param name="options">Options to customize the behavior of the fit bounds operation.</param>
    /// <param name="eventData">Additional event data associated with the operation, if any.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    public async ValueTask FitBounds(LngLatBounds bounds, FitBoundOptions? options = null, object? eventData = null) =>
        await InvokeMapJsVoidAsync("fitBounds", JsContainerId, bounds, options, eventData);

    /// <summary>
    /// Fits the map view to a style layer already added to the map.
    /// </summary>
    /// <remarks>
    /// This method first uses stable source bounds when available, such as GeoJSON source bounds,
    /// vector/raster source metadata bounds, or image/video coordinates. If no source bounds are
    /// available, it falls back to features currently loaded for the layer.
    /// </remarks>
    /// <param name="layerId">The style layer identifier.</param>
    /// <param name="options">Optional fit bounds options.</param>
    /// <returns><c>true</c> when bounds were applied; otherwise <c>false</c>.</returns>
    public async ValueTask<bool> FitToLayer(string layerId, FitBoundOptions? options = null) =>
        await InvokeMapJsAsync<bool>("fitToLayer", JsContainerId, layerId, options);

    /// <summary>
    /// Fits the map view to stable bounds declared or calculated by a source.
    /// </summary>
    /// <remarks>
    /// For vector and raster sources this uses the source <c>bounds</c> metadata when present.
    /// For GeoJSON sources this uses MapLibre's source bounds calculation.
    /// </remarks>
    /// <param name="sourceId">The source identifier.</param>
    /// <param name="options">Optional fit bounds options.</param>
    /// <returns><c>true</c> when bounds were applied; otherwise <c>false</c>.</returns>
    public async ValueTask<bool> FitToSourceBounds(string sourceId, FitBoundOptions? options = null) =>
        await InvokeMapJsAsync<bool>("fitToSourceBounds", JsContainerId, sourceId, options);

    /// <summary>
    /// Fits the map view to features currently loaded for a style layer.
    /// </summary>
    /// <remarks>
    /// This is useful for vector tile layers without source bounds metadata, but the result depends
    /// on the tiles currently loaded by MapLibre and may not cover the entire dataset.
    /// </remarks>
    /// <param name="layerId">The style layer identifier.</param>
    /// <param name="options">Optional fit bounds options.</param>
    /// <returns><c>true</c> when bounds were applied; otherwise <c>false</c>.</returns>
    public async ValueTask<bool> FitToLoadedLayerFeatures(string layerId, FitBoundOptions? options = null) =>
        await InvokeMapJsAsync<bool>("fitToLoadedLayerFeatures", JsContainerId, layerId, options);

    /// <summary>
    /// Sets or clears the map's geographical bounds.
    /// </summary>
    /// <param name="bounds">The maximum bounds to set, or null to remove the map's maximum bounds.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    /// <see href="https://maplibre.org/maplibre-gl-js/docs/API/classes/Map/#setmaxbounds">setMaxBounds</see>
    public async ValueTask SetMaxBounds(LngLatBounds? bounds) =>
        await InvokeMapJsVoidAsync("setMaxBounds", JsContainerId, bounds);

    /// <summary>
    /// Pans, rotates, and zooms the map to fit the bounding box formed by two given screen points
    /// after rotating the map to the specified bearing. If the current map bearing is passed, the map will
    /// zoom without rotating.
    /// </summary>
    /// <remarks>
    /// Triggers the following events during the animation lifecycle: <c>movestart</c>, <c>move</c>, <c>moveend</c>,
    /// <c>zoomstart</c>, <c>zoom</c>, <c>zoomend</c>, and <c>rotate</c>.
    /// </remarks>
    /// <param name="p0">The first screen point, specified in pixel coordinates.</param>
    /// <param name="p1">The second screen point, specified in pixel coordinates.</param>
    /// <param name="bearing">The desired final map bearing, in degrees, for the animation.</param>
    /// <param name="options">Optional parameters to customize the animation behavior and padding.</param>
    /// <param name="eventData">Additional data to include with the triggered animation events.</param>
    /// <example>
    /// <code>
    /// var p0 = new PointLike(220, 400);
    /// var p1 = new PointLike(500, 900);
    /// await map.FitScreenCoordinates(p0, p1, map.GetBearing(), new FitBoundOptions
    /// {
    ///     Padding = new PaddingOptions { Top = 10, Bottom = 25, Left = 15, Right = 5 }
    /// });
    /// </code>
    /// </example>
    public async ValueTask FitScreenCoordinates(PointLike p0, PointLike p1, double bearing,
        FitBoundOptions? options = null, object? eventData = null) =>
        await InvokeMapJsVoidAsync("fitScreenCoordinates", JsContainerId, p0, p1, bearing, options, eventData);

    /// <summary>
    /// Smoothly transitions the map by animating changes to the center, zoom, bearing, pitch, and roll properties.
    /// The animation follows a flight-like curve, incorporating zooming and panning to maintain orientation over large distances.
    /// </summary>
    /// <remarks>
    /// Triggers the following events during the animation lifecycle: <c>movestart</c>, <c>move</c>, <c>moveend</c>,
    /// <c>zoomstart</c>, <c>zoom</c>, <c>zoomend</c>, <c>pitchstart</c>, <c>pitch</c>, <c>pitchend</c>, <c>rollstart</c>,
    /// <c>roll</c>, <c>rollend</c>, and <c>rotate</c>. The animation will be skipped and instead transition
    /// immediately if the userвЂ™s operating system has the вЂreduced motionвЂ™ accessibility feature enabled, unless the
    /// <paramref name="options"/> object includes <c>essential: true</c>.
    /// </remarks>
    /// <param name="options">Describes the animation destination and transition behavior. Includes camera and animation properties.</param>
    /// <param name="eventData">Additional data to include with triggered animation events.</param>
    /// <example>
    /// <code>
    /// // Fly to a specific location with default duration and easing.
    /// await map.FlyTo(new FlyToOptions { Center = new LngLat(0, 0), Zoom = 9 });
    ///
    /// // Customize the flight animation with specific options.
    /// await map.FlyTo(new FlyToOptions
    /// {
    ///     Center = new LngLat(0, 0),
    ///     Zoom = 9,
    ///     Speed = 0.2,
    ///     Curve = 1,
    ///     Easing = t => t
    /// });
    /// </code>
    /// </example>
    public async ValueTask FlyTo(FlyToOptions options, object? eventData = null) =>
        await InvokeMapJsVoidAsync("flyTo", JsContainerId, options, eventData);

    /// <summary>
    /// Gets the bearing of the map's current view direction.
    /// </summary>
    /// <returns>Returns the map's current bearing, a value in degrees.</returns>
    public async ValueTask<double> GetBearing() =>
        await InvokeMapJsAsync<double>("getBearing", JsContainerId);

    /// <summary>
    /// Gets the geographical bounds visible in the current viewport.
    /// </summary>
    /// <returns>The <see cref="LngLatBounds"/> object representing the visible geographical bounds.</returns>
    public async ValueTask<LngLatBounds> GetBounds() =>
        await InvokeMapJsAsync<LngLatBounds>("getBounds", JsContainerId);

    /// <summary>
    /// Gets the elevation of the camera target with respect to the terrain.
    /// </summary>
    /// <returns>The elevation of the center point in meters.</returns>
    public async ValueTask<double> GetCameraTargetElevation() =>
        await InvokeMapJsAsync<double>("getCameraTargetElevation", JsContainerId);

    /// <summary>
    /// Gets a reference to the map's HTML canvas element.
    /// </summary>
    /// <returns>A JSObjectReference representing the canvas element.</returns>
    public async ValueTask<IJSObjectReference> GetCanvas() =>
        await InvokeMapJsAsync<IJSObjectReference>("getCanvas", JsContainerId);

    /// <summary>
    /// Sets the CSS cursor style on the map canvas.
    /// </summary>
    /// <param name="cursor">The CSS cursor value. Pass null or empty to restore the default.</param>
    public async ValueTask SetCanvasCursor(string? cursor) =>
        await InvokeMapJsVoidAsync("setCanvasCursor", JsContainerId, cursor ?? string.Empty);

    /// <summary>
    /// Gets the container of the map's canvas element.
    /// </summary>
    /// <returns>A JSObjectReference representing the canvas container.</returns>
    public async ValueTask<IJSObjectReference> GetCanvasContainer() =>
        await InvokeMapJsAsync<IJSObjectReference>("getCanvasContainer", JsContainerId);

    /// <summary>
    /// Gets the geographical center of the current map view.
    /// </summary>
    /// <returns>A <see cref="LngLat"/> representing the center of the viewport.</returns>
    public async ValueTask<LngLat> GetCenter() =>
        await InvokeMapJsAsync<LngLat>("getCenter", JsContainerId);

    /// <summary>
    /// Returns center, zoom, bearing, and pitch in a single round-trip.
    /// </summary>
    public async ValueTask<MapViewState> GetViewState() =>
        await InvokeMapJsAsync<MapViewState>("getViewState", JsContainerId);

    /// <summary>
    /// Atomically applies center, zoom, bearing, pitch, and optional padding.
    /// </summary>
    public async ValueTask ApplyViewStateAsync(MapViewState state, bool animate = false)
    {
        ArgumentNullException.ThrowIfNull(state);
        await InvokeMapJsVoidAsync("applyViewState", JsContainerId, new
        {
            center = state.Center,
            zoom = state.Zoom,
            bearing = state.Bearing,
            pitch = state.Pitch,
            padding = state.Padding,
            animate
        });
    }

    /// <summary>
    /// Returns the value of centerClampedToGround.
    /// If true, the elevation of the center point will automatically be set to the terrain elevation (or zero if
    /// terrain is not enabled). If false, the elevation of the center point will default to sea level and will not
    /// automatically update. Defaults to true. Needs to be set to false to keep the camera above ground when pitch > 90 degrees.
    /// </summary>
    /// <returns></returns>
    public async ValueTask<bool> GetCenterClampedToGround() =>
        await InvokeMapJsAsync<bool>("getCenterClampedToGround", JsContainerId);

    /// <summary>
    /// Returns the elevation of the map's center point.
    /// </summary>
    /// <returns></returns>
    public async ValueTask<double> GetCenterElevation() =>
        await InvokeMapJsAsync<double>("getCenterElevation", JsContainerId);

    /// <summary>
    /// Returns the map's containing HTML element.
    /// </summary>
    /// <returns>A task that represents the asynchronous operation, resulting in a JavaScript object reference to the container element.</returns>
    public async ValueTask<IJSObjectReference> GetContainer() =>
        await InvokeMapJsAsync<IJSObjectReference>("getContainer", JsContainerId);

    /// <summary>
    /// Gets the state of a feature. A feature's state is a set of user-defined key-value pairs that are assigned to a
    /// feature at runtime. Features are identified by their feature.id attribute, which can be any number or string.
    /// Note: To access the values in a feature's state object for the purposes of styling the feature, use the feature-state expression.
    /// </summary>
    /// <param name="feature">The feature whose state is to be retrieved.</param>
    /// <returns>A task representing the asynchronous operation, with the result containing the state of the feature as an object.</returns>
    public async ValueTask<object> GetFeatureState(FeatureIdentifier feature) =>
        await InvokeMapJsAsync<object>("getFeatureState", JsContainerId, feature);

    /// <summary>
    /// Returns the filter applied to the specified style layer.
    /// </summary>
    /// <param name="layerId"></param>
    /// <returns></returns>
    public async ValueTask<JsonElement?> GetFilter(string layerId) =>
        await InvokeMapJsAsync<JsonElement?>("getFilter", JsContainerId, layerId);

    /// <summary>
    /// Returns the value of the style's glyphs URL
    /// </summary>
    /// <returns></returns>
    public async ValueTask<string> GetGlyphs() =>
        await InvokeMapJsAsync<string>("getGlyphs", JsContainerId);

    /// <summary>
    /// Returns an image, specified by ID, currently available in the map. This includes both images from the style's
    /// original sprite and any images that have been added at runtime using Map#addImage.
    /// </summary>
    /// <param name="id"></param>
    /// <returns></returns>
    public async ValueTask<string> GetImage(string id) =>
        await InvokeMapJsAsync<string>("getImage", JsContainerId, id);

    /// <summary>
    /// Returns the layer with the specified ID in the map's style.
    /// </summary>
    /// <param name="id"></param>
    /// <returns></returns>
    public async ValueTask<object> GetLayer(string id) =>
        await InvokeMapJsAsync<object>("getLayer", JsContainerId, id);

    /// <summary>
    /// Returns the layer with the specified ID deserialized to a typed <see cref="Layer"/> model.
    /// </summary>
    public async ValueTask<Layer?> GetLayerAsLayer(string id)
    {
        var json = await InvokeMapJsAsync<JsonElement?>("getLayer", JsContainerId, id);
        if (json is null || json.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        return JsonSerializer.Deserialize<Layer>(json.Value.GetRawText(), MapLibreJsonSerializer.Options);
    }

    /// <summary>
    /// Checks if a layer exists in the map's style by its ID.
    /// </summary>
    /// <param name="id">The ID of the layer to check.</param>
    /// <returns>True if the layer exists, false otherwise.</returns>
    public async ValueTask<bool> HasLayer(string id) =>
        await InvokeMapJsAsync<bool>("hasLayer", JsContainerId, id);

    /// <summary>
    /// Returns the subset of <paramref name="ids"/> that currently exist as style layers.
    /// </summary>
    public async ValueTask<string[]> WhichLayersExist(IReadOnlyList<string> ids) =>
        await InvokeMapJsAsync<string[]>("whichLayersExist", JsContainerId, ids);

    /// <summary>
    /// Return the ids of all layers currently in the style, including custom layers, in order.
    /// </summary>
    /// <returns></returns>
    public async ValueTask<string[]> GetLayersOrder() =>
        await InvokeMapJsAsync<string[]>("getLayersOrder", JsContainerId);

    /// <summary>
    /// Returns the value of a layout property in the specified style layer.
    /// </summary>
    /// <param name="layerId"></param>
    /// <param name="name"></param>
    /// <returns></returns>
    public async ValueTask<object> GetLayoutProperty(string layerId, string name) =>
        await InvokeMapJsAsync<object>("getLayoutProperty", JsContainerId, layerId, name);

    /// <summary>
    /// Retrieves the maximum geographical bounds the map is constrained to.
    /// </summary>
    /// <returns>An object representing the map's maximum bounds or null if not set.</returns>
    public async ValueTask<LngLatBounds?> GetMaxBounds() =>
        await InvokeMapJsAsync<LngLatBounds?>("getMaxBounds", JsContainerId);

    /// <summary>
    /// Retrieves the map's maximum allowable pitch.
    /// </summary>
    /// <returns>The maximum allowable pitch in degrees.</returns>
    public async ValueTask<double> GetMaxPitch() =>
        await InvokeMapJsAsync<double>("getMaxPitch", JsContainerId);

    /// <summary>
    /// Retrieves the map's maximum allowable zoom level.
    /// </summary>
    /// <returns>The maximum zoom level allowed by the map.</returns>
    public async ValueTask<double> GetMaxZoom() =>
        await InvokeMapJsAsync<double>("getMaxZoom", JsContainerId);

    /// <summary>
    /// Retrieves the map's minimum allowable pitch.
    /// </summary>
    /// <returns>The minimum allowable pitch in degrees.</returns>
    public async ValueTask<double> GetMinPitch() =>
        await InvokeMapJsAsync<double>("getMinPitch", JsContainerId);

    /// <summary>
    /// Retrieves the map's minimum allowable zoom level.
    /// </summary>
    /// <returns>The minimum zoom level allowed by the map.</returns>
    public async ValueTask<double> GetMinZoom() =>
        await InvokeMapJsAsync<double>("getMinZoom", JsContainerId);

    /// <summary>
    /// Retrieves the current padding applied to the map's viewport.
    /// </summary>
    /// <returns>An object representing padding options applied to the map.</returns>
    public async ValueTask<PaddingOptions> GetPadding() =>
        await InvokeMapJsAsync<PaddingOptions>("getPadding", JsContainerId);

    /// <summary>
    /// Retrieves the value of a specific paint property of a specified layer.
    /// </summary>
    /// <param name="layerId">The ID of the layer to get the paint property from.</param>
    /// <param name="name">The name of the paint property.</param>
    /// <returns>The value of the specified paint property.</returns>
    public async ValueTask<object?> GetPaintProperty(string layerId, string name) =>
        await InvokeMapJsAsync<object?>("getPaintProperty", JsContainerId, layerId, name);

    /// <summary>
    /// Retrieves the current pitch (tilt) of the map in degrees.
    /// </summary>
    /// <returns>The map's current pitch value.</returns>
    public async ValueTask<double> GetPitch() =>
        await InvokeMapJsAsync<double>("getPitch", JsContainerId);

    /// <summary>
    /// Changes the tile level-of-detail behaviour of a source (or of every source when
    /// <paramref name="sourceId"/> is null): how many distinct zoom levels may be on screen and how many more tiles
    /// may load at high pitch. Has no effect at pitch 0.
    /// </summary>
    public async ValueTask SetSourceTileLodParams(
        double maxZoomLevelsOnScreen,
        double tileCountMaxMinRatio,
        string? sourceId = null) =>
        await InvokeMapJsVoidAsync(
            "setSourceTileLodParams", JsContainerId, maxZoomLevelsOnScreen, tileCountMaxMinRatio, sourceId);

    /// <summary>
    /// Retrieves the map's pixel ratio.
    /// </summary>
    /// <returns>The pixel ratio of the map.</returns>
    public async ValueTask<double> GetPixelRatio() =>
        await InvokeMapJsAsync<double>("getPixelRatio", JsContainerId);

    /// <summary>
    /// Sets the pixel ratio used to scale the canvas resolution (MapLibre may clamp it to <c>maxCanvasSize</c>).
    /// </summary>
    public async ValueTask SetPixelRatio(double pixelRatio) =>
        await InvokeMapJsVoidAsync("setPixelRatio", JsContainerId, pixelRatio);

    /// <summary>
    /// Retrieves the projection specification of the map.
    /// </summary>
    /// <returns>An object representing the map's projection specification.</returns>
    public async ValueTask<object> GetProjection() =>
        await InvokeMapJsAsync<object>("getProjection", JsContainerId);

    /// <summary>
    /// Returns the state of whether multiple world copies are rendered or not.
    /// </summary>
    /// <returns>True if multiple world copies are rendered; otherwise, false.</returns>
    public async ValueTask<bool> GetRenderWorldCopies() =>
        await InvokeMapJsAsync<bool>("getRenderWorldCopies", JsContainerId);

    /// <summary>
    /// Retrieves the current roll angle of the map in degrees.
    /// </summary>
    /// <returns>The current roll value of the map.</returns>
    public async ValueTask<double> GetRoll() =>
        await InvokeMapJsAsync<double>("getRoll", JsContainerId);

    /// <summary>
    /// Retrieves a source from the map's style by its ID.
    /// </summary>
    /// <param name="id">The ID of the source to retrieve.</param>
    /// <returns>The source object if found, or null if not found.</returns>
    public async ValueTask<ISource?> GetSource(string id) =>
        await InvokeMapJsAsync<ISource?>("getSource", JsContainerId, id);

    /// <summary>
    /// Returns the source with the specified ID deserialized to a typed <see cref="ISource"/> model.
    /// </summary>
    public async ValueTask<ISource?> GetSourceAsSource(string id)
    {
        var json = await InvokeMapJsAsync<JsonElement?>("getSource", JsContainerId, id);
        if (json is null || json.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        return JsonSerializer.Deserialize<ISource>(json.Value.GetRawText(), MapLibreJsonSerializer.Options);
    }

    /// <summary>
    /// Checks if a source exists in the map's style by its ID.
    /// </summary>
    /// <param name="id">The ID of the source to check.</param>
    /// <returns>True if the source exists, false otherwise.</returns>
    public async ValueTask<bool> HasSource(string id) =>
        await InvokeMapJsAsync<bool>("hasSource", JsContainerId, id);

    /// <summary>
    /// Returns the subset of <paramref name="ids"/> that currently exist as style sources.
    /// </summary>
    public async ValueTask<string[]> WhichSourcesExist(IReadOnlyList<string> ids) =>
        await InvokeMapJsAsync<string[]>("whichSourcesExist", JsContainerId, ids);

    /// <summary>
    /// Returns the value of a global state property.
    /// </summary>
    public async ValueTask<object?> GetGlobalStateProperty(string propertyName) =>
        await InvokeMapJsAsync<object?>("getGlobalStateProperty", JsContainerId, propertyName);

    /// <summary>
    /// Returns the whole global state of the style: property name to value (MapLibre 6.14+).
    /// </summary>
    public async ValueTask<Dictionary<string, object?>> GetGlobalState() =>
        await InvokeMapJsAsync<Dictionary<string, object?>>("getGlobalState", JsContainerId);

    /// <summary>
    /// Retrieves the style's sprite as a list of objects.
    /// </summary>
    /// <returns>A list of objects representing the style's sprite.</returns>
    public async ValueTask<object[]> GetSprite() =>
        await InvokeMapJsAsync<object[]>("getSprite", JsContainerId);

    /// <summary>
    /// Retrieves the map's style specification.
    /// </summary>
    /// <returns>An object representing the style specification of the map.</returns>
    public async ValueTask<object> GetStyle() =>
        await InvokeMapJsAsync<object>("getStyle", JsContainerId);

    /// <summary>
    /// Retrieves the map's style specification as a <see cref="JsonElement"/>.
    /// </summary>
    public async ValueTask<JsonElement> GetStyleAsJsonElement() =>
        await InvokeMapJsAsync<JsonElement>("getStyle", JsContainerId);

    /// <summary>
    /// Returns the URL the style was loaded from, or <c>null</c> when the style was given as an object
    /// (MapLibre 6.8+).
    /// </summary>
    public async ValueTask<string?> GetStyleUrl() =>
        await InvokeMapJsAsync<string?>("getStyleUrl", JsContainerId);

    /// <summary>
    /// Sets the style's <c>font-faces</c> property, which points at the font files used to render
    /// complex scripts (MapLibre 6.7+). Pass <c>null</c> to clear it.
    /// </summary>
    public async ValueTask SetFontFaces(Dictionary<string, FontFaceValue>? fontFaces) =>
        await InvokeMapJsVoidAsync("setFontFaces", JsContainerId, fontFaces);

    /// <summary>
    /// Returns the style's <c>font-faces</c> property, or <c>null</c> when it is not set (MapLibre 6.7+).
    /// </summary>
    public async ValueTask<Dictionary<string, FontFaceValue>?> GetFontFaces() =>
        await InvokeMapJsAsync<Dictionary<string, FontFaceValue>?>("getFontFaces", JsContainerId);

    /// <summary>
    /// Retrieves the terrain options if terrain is loaded.
    /// </summary>
    /// <returns>An object representing terrain options, or null if not loaded.</returns>
    public async ValueTask<object?> GetTerrain() =>
        await InvokeMapJsAsync<object?>("getTerrain", JsContainerId);

    /// <summary>
    /// Enables 3D terrain using a raster-dem source.
    /// </summary>
    public async ValueTask SetTerrain(TerrainSpecification? terrain)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("setTerrain", terrain);
            return;
        }

        await InvokeMapJsVoidAsync("setTerrain", JsContainerId, terrain);
    }

    /// <summary>
    /// Retrieves the sky configuration of the map style.
    /// </summary>
    public async ValueTask<SkySpecification?> GetSky() =>
        await InvokeMapJsAsync<SkySpecification?>("getSky", JsContainerId);

    /// <summary>
    /// Sets the sky configuration of the map style.
    /// </summary>
    public async ValueTask SetSky(SkySpecification? sky)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("setSky", sky);
            return;
        }

        await InvokeMapJsVoidAsync("setSky", JsContainerId, sky);
    }

    /// <summary>
    /// Retrieves the light configuration of the map style.
    /// </summary>
    public async ValueTask<LightSpecification?> GetLight() =>
        await InvokeMapJsAsync<LightSpecification?>("getLight", JsContainerId);

    /// <summary>
    /// Sets the light configuration of the map style.
    /// </summary>
    public async ValueTask SetLight(LightSpecification? light)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("setLight", light);
            return;
        }

        await InvokeMapJsVoidAsync("setLight", JsContainerId, light);
    }

    /// <summary>
    /// Overrides the map transform constraint callback at runtime (MapLibre 5.10+).
    /// </summary>
    public async ValueTask SetTransformConstrain(Func<TransformConstrainState, TransformConstrainState> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);

        _transformConstrainReference?.Dispose();
        _transformConstrainReference = DotNetObjectReference.Create(new TransformConstrainCallbackHandler(handler));
        await InvokeMapJsVoidAsync("setTransformConstrain", JsContainerId, _transformConstrainReference);
    }

    /// <summary>
    /// Sets a callback to customize HTTP requests for map resources (tiles, glyphs, sprites, etc.).
    /// The callback must return a MapLibre <c>RequestParameters</c> object: set only the fields you want
    /// to override. Optional fields such as <c>credentials</c> must be omitted when unused.
    /// Pass <c>null</c> to clear the callback.
    /// </summary>
    /// <remarks>
    /// Prefer cookies, signed URLs, or <c>setJsTransformRequestPolicy</c> for tile traffic.
    /// A synchronous .NET callback on every tile/glyph/sprite request is a hot-path anti-pattern
    /// and must only be used for constant URL/header policies when a JS-only policy is unavailable.
    /// </remarks>
    public async ValueTask SetTransformRequest(Func<TransformRequestInput, TransformRequestResult>? handler)
    {
        _transformRequestReference?.Dispose();
        _transformRequestReference = handler is null
            ? null
            : DotNetObjectReference.Create(new TransformRequestCallbackHandler(handler));
        await InvokeMapJsVoidAsync("setTransformRequest", JsContainerId, _transformRequestReference);
    }

    /// <summary>
    /// Reports whether a transform request is installed — the C#-friendly view of MapLibre 6.19
    /// <c>Map#getTransformRequest</c>, which returns the request function itself and therefore cannot cross
    /// the JS interop boundary. Covers a .NET callback, a JS policy and a <see cref="MapOptions.TransformRequest"/>.
    /// </summary>
    public async ValueTask<bool> HasTransformRequest() =>
        await InvokeMapJsAsync<bool>("hasTransformRequest", JsContainerId);

    /// <summary>
    /// Supplies missing style images (MapLibre GL JS v6+). Call <see cref="AddImage"/> inside
    /// the resolver before the returned task completes. Pass <c>null</c> to clear.
    /// </summary>
    public async ValueTask SetMissingStyleImageResolver(Func<string, Task>? handler)
    {
        _missingStyleImageResolverReference?.Dispose();
        _missingStyleImageResolverReference = handler is null
            ? null
            : DotNetObjectReference.Create(new MissingStyleImageResolverCallbackHandler(handler));
        await InvokeMapJsVoidAsync(
            "setMissingStyleImageResolver", JsContainerId, _missingStyleImageResolverReference);
    }

    /// <summary>
    /// Sets the event parent to bubble events to another map instance, or clears the parent when <paramref name="parentMapId"/> is null.
    /// </summary>
    /// <param name="parentMapId">The <see cref="MapId"/> of the parent map, or null to clear.</param>
    /// <param name="data">Optional data passed with bubbled events.</param>
    public async ValueTask SetEventedParent(string? parentMapId, object? data = null) =>
        await InvokeMapJsVoidAsync("setEventedParent", JsContainerId, parentMapId, data);

    /// <summary>
    /// Adds a custom layer backed by .NET render callbacks.
    /// </summary>
    public async ValueTask AddCustomLayer(string layerId, CustomLayerOptions options, CustomLayerHandler handler, string? beforeId = null)
    {
        ArgumentNullException.ThrowIfNull(handler);

        if (_customLayerHandlers.TryRemove(layerId, out var existing))
        {
            existing.Dispose();
        }

        var reference = DotNetObjectReference.Create(handler);
        _customLayerHandlers[layerId] = reference;
        await InvokeMapJsVoidAsync("addCustomLayer", JsContainerId, layerId, options, reference, beforeId);
    }

    /// <summary>
    /// Freezes MapLibre's internal clock for deterministic rendering (MapLibre 5.10+).
    /// </summary>
    public async ValueTask TimeControlSetNow(double timestamp) =>
        await InvokeMapJsVoidAsync("timeControlSetNow", timestamp);

    /// <summary>
    /// Restores MapLibre's internal clock to real time (MapLibre 5.10+).
    /// </summary>
    public async ValueTask TimeControlRestoreNow() =>
        await InvokeMapJsVoidAsync("timeControlRestoreNow");

    /// <summary>
    /// Returns whether MapLibre time is frozen (MapLibre 5.10+).
    /// </summary>
    public async ValueTask<bool> TimeControlIsFrozen() =>
        await InvokeMapJsAsync<bool>("timeControlIsFrozen");

    /// <summary>
    /// Retrieves the map's current vertical field of view in degrees.
    /// </summary>
    /// <returns>The map's vertical field of view in degrees.</returns>
    public async ValueTask<double> GetVerticalFieldOfView() =>
        await InvokeMapJsAsync<double>("getVerticalFieldOfView", JsContainerId);

    /// <summary>
    /// Retrieves the map's current zoom level.
    /// </summary>
    /// <returns>The current zoom level of the map.</returns>
    public async ValueTask<double> GetZoom() =>
        await InvokeMapJsAsync<double>("getZoom", JsContainerId);

    /// <summary>
    /// Returns the zoom snap step.
    /// </summary>
    public async ValueTask<double> GetZoomSnap() =>
        await InvokeMapJsAsync<double>("getZoomSnap", JsContainerId);

    /// <summary>
    /// Sets the zoom snap step: zooming via keyboard, wheel, buttons, double click or double tap lands on multiples
    /// of <paramref name="zoomSnap"/> (1.0 rounds to whole levels).
    /// </summary>
    public async ValueTask SetZoomSnap(double zoomSnap) =>
        await InvokeMapJsVoidAsync("setZoomSnap", JsContainerId, zoomSnap);

    /// <summary>
    /// Returns the pitch (degrees) above which anisotropic filtering is applied to raster layers.
    /// </summary>
    public async ValueTask<double> GetAnisotropicFilterPitch() =>
        await InvokeMapJsAsync<double>("getAnisotropicFilterPitch", JsContainerId);

    /// <summary>
    /// Sets the pitch (degrees) above which anisotropic filtering is applied to raster layers.
    /// </summary>
    public async ValueTask SetAnisotropicFilterPitch(double pitch) =>
        await InvokeMapJsVoidAsync("setAnisotropicFilterPitch", JsContainerId, pitch);

    /// <summary>
    /// Returns the zoom level at which a clustered GeoJSON source expands the given cluster.
    /// </summary>
    public async ValueTask<double> GetClusterExpansionZoom(string sourceId, int clusterId) =>
        await InvokeMapJsAsync<double>(
            "getClusterExpansionZoom",
            JsContainerId,
            sourceId,
            clusterId);

    /// <summary>
    /// Returns leaf features contained by a cluster in a GeoJSON source.
    /// </summary>
    public async ValueTask<JsonElement> GetClusterLeaves(
        string sourceId,
        int clusterId,
        int limit = 10,
        int offset = 0) =>
        await InvokeMapJsAsync<JsonElement>(
            "getClusterLeaves",
            JsContainerId,
            sourceId,
            clusterId,
            limit,
            offset);

    /// <summary>
    /// Returns the immediate children of a cluster in a GeoJSON source.
    /// </summary>
    public async ValueTask<JsonElement> GetClusterChildren(string sourceId, int clusterId) =>
        await InvokeMapJsAsync<JsonElement>(
            "getClusterChildren",
            JsContainerId,
            sourceId,
            clusterId);

    /// <summary>
    /// Eases the camera to the zoom at which the given cluster expands.
    /// </summary>
    public async ValueTask ExpandClusterAsync(string sourceId, int clusterId, LngLat center, int durationMs = 400)
    {
        var zoom = await GetClusterExpansionZoom(sourceId, clusterId);
        await EaseTo(new EaseToOptions
        {
            Center = center,
            Zoom = zoom,
            Duration = durationMs
        });
    }

    /// <summary>
    /// Adds a clustered GeoJSON point source and the default cluster / count / unclustered layers.
    /// </summary>
    public async ValueTask EnsureClusteredGeoJsonAsync(
        IFeature data,
        ClusterLayerSetOptions options,
        string? beforeId = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(options);
        var set = ClusterLayerSet.Create(data, options);
        await AddSource(options.SourceId, set.Source);
        await EnsureLayer(set.Clusters, beforeId);
        await EnsureLayer(set.ClusterCount, beforeId);
        await EnsureLayer(set.Unclustered, beforeId);
    }

    /// <summary>
    /// Checks if a specific control exists on the map.
    /// </summary>
    /// <param name="control">The control instance to check for, as returned by <see cref="AddControl"/>.</param>
    /// <returns>True if the control exists on the map; otherwise, false.</returns>
    public async ValueTask<bool> HasControl(IJSObjectReference control) =>
        await InvokeMapJsAsync<bool>("hasControl", JsContainerId, control);

    /// <summary>
    /// Checks whether a specific image ID exists in the map's style.
    /// </summary>
    /// <param name="id">The image ID to check.</param>
    /// <returns>True if the image exists; otherwise, false.</returns>
    public async ValueTask<bool> HasImage(string id) =>
        await InvokeMapJsAsync<bool>("hasImage", JsContainerId, id);

    /// <summary>
    /// Determines if the map is currently moving.
    /// </summary>
    /// <returns>True if the map is moving; otherwise, false.</returns>
    public async ValueTask<bool> IsMoving() =>
        await InvokeMapJsAsync<bool>("isMoving", JsContainerId);

    /// <summary>
    /// Determines if the map is currently rotating.
    /// </summary>
    /// <returns>True if the map is rotating; otherwise, false.</returns>
    public async ValueTask<bool> IsRotating() =>
        await InvokeMapJsAsync<bool>("isRotating", JsContainerId);

    /// <summary>
    /// Determines if a source with the given ID is loaded in the map.
    /// </summary>
    /// <param name="id">The ID of the source to check.</param>
    /// <returns>True if the source is loaded; otherwise, false.</returns>
    public async ValueTask<bool> IsSourceLoaded(string id) =>
        await InvokeMapJsAsync<bool>("isSourceLoaded", JsContainerId, id);

    /// <summary>
    /// Determines if the map's style is fully loaded.
    /// </summary>
    /// <returns>True if the style is fully loaded; otherwise, false.</returns>
    public async ValueTask<bool> IsStyleLoaded() =>
        await InvokeMapJsAsync<bool>("isStyleLoaded", JsContainerId);

    /// <summary>
    /// Determines if the map is currently zooming.
    /// </summary>
    /// <returns>True if the map is zooming; otherwise, false.</returns>
    public async ValueTask<bool> IsZooming() =>
        await InvokeMapJsAsync<bool>("isZooming", JsContainerId);

    /// <summary>
    /// Instantly moves the map camera to a new location, zoom, bearing, pitch, or roll without animation.
    /// Unspecified properties in <paramref name="options"/> will retain their current values.
    /// </summary>
    /// <param name="options">
    /// An object specifying the new camera state, such as center, zoom, pitch, bearing, or roll.
    /// </param>
    /// <param name="eventData">
    /// Optional. Extra data to attach to any events triggered by this method.
    /// </param>
    public async ValueTask JumpTo(JumpToOptions options, object? eventData = null) =>
        await InvokeMapJsVoidAsync("jumpTo", JsContainerId, options, eventData);

    /// <summary>
    /// Determines if there are any registered listeners for a given event type on the map.
    /// </summary>
    /// <param name="type">The event type to check.</param>
    /// <returns>True if a listener exists for the given event type; otherwise, false.</returns>
    public async ValueTask<bool> Listens(string type) =>
        await InvokeMapJsAsync<bool>("listens", JsContainerId, type);

    /// <summary>
    /// Lists all image IDs available in the map's style.
    /// </summary>
    /// <returns>An array of image IDs available in the style.</returns>
    public async ValueTask<string[]> ListImages() =>
        await InvokeMapJsAsync<string[]>("listImages", JsContainerId);

    /// <summary>
    /// Checks if the map is fully loaded.
    /// </summary>
    /// <returns>True if the map is fully loaded; otherwise, false.</returns>
    public async ValueTask<bool> Loaded() =>
        await InvokeMapJsAsync<bool>("loaded", JsContainerId);

    /// <summary>
    /// Loads an image from an external URL and returns it.
    /// </summary>
    /// <param name="url">The URL of the image to load.</param>
    /// <returns>
    /// A handle to the loaded image resource, ready to pass directly into <see cref="UpdateImage"/>
    /// (or <see cref="AddImage"/>).
    /// </returns>
    public async ValueTask<IJSObjectReference> LoadImage(string url) =>
        await InvokeMapJsAsync<IJSObjectReference>("loadImage", JsContainerId, url);

    /// <summary>
    /// Moves a layer to a different z-position in the style.
    /// </summary>
    /// <param name="id">The ID of the layer to move.</param>
    /// <param name="beforeId">The ID of the target layer to place the layer before.</param>
  public async ValueTask MoveLayer(string id, string? beforeId = null)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("moveLayer", id, beforeId);
            return;
        }

        await InvokeMapJsVoidAsync("moveLayer", JsContainerId, id, beforeId);
    }

    /// <summary>
    /// Sets layer z-order. <paramref name="ids"/> are bottom-to-top (same convention as <see cref="GetLayersOrder"/>).
    /// Missing ids are skipped.
    /// </summary>
    public async ValueTask SetLayerOrder(IReadOnlyList<string> ids)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("setLayerOrder", ids);
            return;
        }

        await InvokeMapJsVoidAsync("setLayerOrder", JsContainerId, ids);
    }

    /// <summary>
    /// Pans the map by a specified offset.
    /// </summary>
    /// <param name="offset">The offset by which to pan the map, in pixels.</param>
    /// <param name="options">Additional pan options (e.g., animation parameters).</param>
    /// <param name="eventData">Optional event data associated with the operation.</param>
    public async ValueTask PanBy(PointLike offset, EaseToOptions? options = null, object? eventData = null) =>
        await InvokeMapJsVoidAsync("panBy", JsContainerId, offset, options, eventData);

    /// <summary>
    /// Pans the map to the given geographical location.
    /// </summary>
    /// <param name="lngLat">The target longitude and latitude to pan to.</param>
    /// <param name="options">Additional options (e.g., duration).</param>
    /// <param name="eventData">Optional event data.</param>
    public async ValueTask PanTo(LngLat lngLat, EaseToOptions? options = null, object? eventData = null) =>
        await InvokeMapJsVoidAsync("panTo", JsContainerId, lngLat, options, eventData);

    /// <summary>
    /// Projects geographical coordinates to pixel coordinates in the current map view.
    /// </summary>
    /// <param name="lngLat">The geographical coordinates to project.</param>
    /// <returns>The projected point as pixel coordinates.</returns>
    public async ValueTask<PointLike> Project(LngLat lngLat)
    {
        var result = await InvokeMapJsAsync<double[]>("project", JsContainerId, lngLat);
        return PointLike.FromArray(result);
    }

    /// <summary>
    /// Queries the map for rendered features within a specified geometry or options.
    /// </summary>
    /// <param name="query">
    /// The query geometry: omit for the whole viewport, a single <see cref="PointLike"/>, or an
    /// <c>object[]</c> of two <see cref="PointLike"/> values describing a bounding box.
    /// </param>
    /// <param name="options">Additional query options (e.g., layer IDs).</param>
    /// <returns>An array of features matching the query, matching <see cref="QuerySourceFeatures"/>'s shape.</returns>
    public async ValueTask<IFeature[]> QueryRenderedFeatures(object? query = null, object? options = null) =>
        await InvokeMapJsAsync<IFeature[]>("queryRenderedFeatures", JsContainerId, query, options);

    /// <summary>
    /// Queries rendered features with typed <see cref="QueryRenderedFeaturesOptions"/>.
    /// </summary>
    public ValueTask<IFeature[]> QueryRenderedFeatures(object? query, QueryRenderedFeaturesOptions options) =>
        QueryRenderedFeatures(query, (object)options);

    public async ValueTask<IFeature[]> QueryRenderedFeaturesWithoutGeometriesReturned(object? query = null, object? options = null) =>
        await InvokeMapJsAsync<IFeature[]>("queryRenderedFeaturesWithoutGeometriesReturned", JsContainerId, query, options);

    /// <inheritdoc cref="QueryRenderedFeatures(object?, QueryRenderedFeaturesOptions)"/>
    public ValueTask<IFeature[]> QueryRenderedFeaturesWithoutGeometriesReturned(
        object? query,
        QueryRenderedFeaturesOptions options) =>
        QueryRenderedFeaturesWithoutGeometriesReturned(query, (object)options);

    /// <summary>
    /// Queries rendered features and deserializes them as <see cref="LayerFeatureFeature"/> objects.
    /// </summary>
    public async ValueTask<LayerFeatureFeature[]> QueryRenderedLayerFeatures(object query, object? options = null)
    {
        var json = await InvokeMapJsAsync<string>("queryRenderedFeaturesJson", JsContainerId, query, options);
        return JsonSerializer.Deserialize<LayerFeatureFeature[]>(json, LayerFeatureSerializer) ?? [];
    }

    /// <summary>
    /// Returns an array of <see cref="SimpleFeature"/> objects representing features within the specified vector tile or GeoJSON source that satisfy the query parameters.
    /// </summary>
    /// <param name="sourceId">
    /// The ID of the vector tile or GeoJSON source to query.
    /// </param>
    /// <param name="parameters">
    /// (Optional) Additional options to filter source features, such as <c>sourceLayer</c> or <c>filter</c>.
    /// </param>
    /// <returns>
    /// An array of <see cref="SimpleFeature"/> objects. These include all features that match the query parameters,
    /// regardless of whether they are currently rendered by the style.
    /// </returns>
    /// <remarks>
    /// In contrast to <c>QueryRenderedFeatures</c>, this method includes all matching features from loaded tiles,
    /// whether or not they are visible. Note that features may be split or duplicated across tile boundaries.
    /// </remarks>
    /// <example>
    /// Find all features in the "your-source-layer" layer of a vector source:
    /// <code>
    /// var features = map.QuerySourceFeatures("your-source-id", new QuerySourceFeatureOptions {
    ///     SourceLayer = "your-source-layer"
    /// });
    /// </code>
    /// </example>
    public async ValueTask<IFeature[]> QuerySourceFeatures(string sourceId, QuerySourceFeatureOptions parameters) =>
        await InvokeMapJsAsync<IFeature[]>("querySourceFeatures", JsContainerId, sourceId, parameters);

    /// <summary>
    /// Gets the elevation at a given location, in meters above sea level.
    /// </summary>
    /// <param name="lngLat">
    /// A geographic coordinate representing the location to query. Can be a <c>LngLat</c> object or an array [longitude, latitude].
    /// </param>
    /// <returns>
    /// The elevation in meters above sea level at the specified location. Returns <c>null</c> if terrain is not enabled.
    /// If terrain exaggeration is applied, the returned elevation is multiplied accordingly.
    /// </returns>
    /// <remarks>
    /// This method is useful for accurately positioning custom 3D objects relative to terrain elevation.
    /// </remarks>
    public async ValueTask<double> QueryTerrainElevation(LngLat lngLat) =>
        await InvokeMapJsAsync<double>("queryTerrainElevation", JsContainerId, lngLat);

    /// <summary>
    /// Forces a redraw of the map.
    /// </summary>
    public async ValueTask Redraw() =>
        await InvokeMapJsVoidAsync("redraw", JsContainerId);

    /// <summary>
    /// Cleans up internal resources associated with the map and removes it.
    /// </summary>
    public async ValueTask Remove()
    {
        await InvokeMapJsVoidAsync("remove", JsContainerId);
    }

    /// <summary>
    /// Removes a control from the map.
    /// </summary>
    /// <param name="control">The control to remove, as returned by <see cref="AddControl"/>.</param>
    public async ValueTask RemoveControl(IJSObjectReference control)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("removeControl", control);
            return;
        }
        await InvokeMapJsVoidAsync("removeControl", JsContainerId, control);
    }

    /// <summary>
    /// Removes the state of a feature, setting it back to the default behavior.
    /// <list type="bullet">
    /// <item>If only <c>target.source</c> is specified, it will remove the state for all features from that source.</item>
    /// <item>If <c>target.id</c> is also specified, it removes all keys for that specific feature's state.</item>
    /// <item>If <paramref name="key"/> is also provided, only that key is removed from the feature's state.</item>
    /// </list>
    /// Features are identified by their <c>feature.id</c> attribute, which can be any number or string.
    /// </summary>
    /// <param name="target">
    /// Identifier of where to remove state. It can refer to a source, a specific feature, or a key of a feature.
    /// Feature objects returned from <c>QueryRenderedFeatures</c> or event handlers can be used.
    /// </param>
    /// <param name="key">
    /// (Optional) The key in the feature state to reset.
    /// </param>
    /// <returns>The current map instance.</returns>
    /// <example>
    /// Reset the entire state object for all features in the "my-source" source:
    /// <code>
    /// map.RemoveFeatureState(new FeatureIdentifier { Source = "my-source" });
    /// </code>
    /// </example>
    /// <example>
    /// Reset the entire state object for a specific feature:
    /// <code>
    /// map.RemoveFeatureState(new FeatureIdentifier {
    ///     Source = "my-source",
    ///     SourceLayer = "my-source-layer",
    ///     Id = featureId
    /// });
    /// </code>
    /// </example>
    /// <example>
    /// Reset only the "hover" key for a specific feature:
    /// <code>
    /// map.RemoveFeatureState(new FeatureIdentifier {
    ///     Source = "my-source",
    ///     SourceLayer = "my-source-layer",
    ///     Id = featureId
    /// }, "hover");
    /// </code>
    /// </example>
    public async ValueTask RemoveFeatureState(FeatureIdentifier target, string? key = null)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("removeFeatureState", target, key);
            return;
        }
        await InvokeMapJsVoidAsync("removeFeatureState", JsContainerId, target, key);
    }

    /// <summary>
    /// Removes an image from the map's style by ID.
    /// </summary>
    /// <param name="id">The ID of the image to remove.</param>
    public async ValueTask RemoveImage(string id)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("removeImage", id);
            return;
        }
        await InvokeMapJsVoidAsync("removeImage", JsContainerId, id);
    }

    /// <summary>
    /// Removes a layer from the map by its ID.
    /// </summary>
    /// <param name="id">The ID of the layer to remove.</param>
    public async ValueTask RemoveLayer(string id)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("removeLayer", id);
            return;
        }

        if (_customLayerHandlers.TryRemove(id, out var handler))
        {
            handler.Dispose();
        }

        await InvokeMapJsVoidAsync("removeLayer", JsContainerId, id);
    }

    /// <summary>
    /// Removes a layer when it exists; no-op otherwise.
    /// </summary>
    public async ValueTask RemoveLayerIfExists(string id)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("removeLayerIfExists", id);
            return;
        }

        if (_customLayerHandlers.TryRemove(id, out var handler))
        {
            handler.Dispose();
        }

        await InvokeMapJsVoidAsync("removeLayerIfExists", JsContainerId, id);
    }

    /// <summary>
    /// Removes multiple layers when they exist; missing ids are skipped.
    /// </summary>
    public async ValueTask RemoveLayersIfExist(IReadOnlyList<string> ids)
    {
        if (ids.Count == 0)
        {
            return;
        }

        if (_bulkTransaction is not null)
        {
            foreach (var id in ids)
            {
                if (_customLayerHandlers.TryRemove(id, out var handler))
                {
                    handler.Dispose();
                }
            }

            _bulkTransaction.Add("removeLayersIfExist", ids);
            return;
        }

        foreach (var id in ids)
        {
            if (_customLayerHandlers.TryRemove(id, out var handler))
            {
                handler.Dispose();
            }
        }

        await InvokeMapJsVoidAsync("removeLayersIfExist", JsContainerId, ids);
    }

    /// <summary>
    /// Sets the zoom range of the specified style layer.
    /// </summary>
    public async ValueTask SetLayerZoomRange(string layerId, float minzoom, float maxzoom)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("setLayerZoomRange", layerId, minzoom, maxzoom);
            return;
        }

        await InvokeMapJsVoidAsync("setLayerZoomRange", JsContainerId, layerId, minzoom, maxzoom);
    }

    /// <summary>
    /// Removes a source from the map's style.
    /// </summary>
    /// <param name="id">The ID of the source to remove.</param>
    public async ValueTask RemoveSource(string id)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("removeSource", id);
            return;
        }
        await InvokeMapJsVoidAsync("removeSource", JsContainerId, id);
    }

    /// <summary>
    /// Removes a source when it exists; no-op otherwise.
    /// </summary>
    public async ValueTask RemoveSourceIfExists(string id)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("removeSourceIfExists", id);
            return;
        }

        await InvokeMapJsVoidAsync("removeSourceIfExists", JsContainerId, id);
    }

    /// <summary>
    /// Removes multiple sources when they exist; missing ids are skipped.
    /// </summary>
    public async ValueTask RemoveSourcesIfExist(IReadOnlyList<string> ids)
    {
        if (ids.Count == 0)
        {
            return;
        }

        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("removeSourcesIfExist", ids);
            return;
        }

        await InvokeMapJsVoidAsync("removeSourcesIfExist", JsContainerId, ids);
    }

    /// <summary>
    /// Removes the sprite from the map's style by ID.
    /// </summary>
    /// <param name="id">The ID of the sprite to remove.</param>
    public async ValueTask RemoveSprite(string id)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("removeSprite", id);
            return;
        }
        await InvokeMapJsVoidAsync("removeSprite", JsContainerId, id);
    }

    /// <summary>
    /// Rotates and pitches the map so that north is up (0В° bearing) and pitch and roll are 0В°, with an animated transition.
    /// <br/>
    /// Triggers the following events: movestart, moveend, and rotate.
    /// </summary>
    /// <param name="options">Animation options.</param>
    /// <param name="eventData">Optional event data.</param>
    public async ValueTask ResetNorth(AnimationOptions? options = null, object? eventData = null) =>
        await InvokeMapJsVoidAsync("resetNorth", JsContainerId, options, eventData);

    /// <summary>
    /// Resets the mapвЂ™s north and pitch angles with an animated transition.
    /// <br/>
    /// Triggers the following events: movestart, move, moveend, pitchstart, pitch, pitchend, rollstart, roll, rollend, and rotate.
    /// </summary>
    /// <param name="options">Animation options.</param>
    /// <param name="eventData">Optional event data.</param>
    public async ValueTask ResetNorthPitch(AnimationOptions? options = null, object? eventData = null) =>
        await InvokeMapJsVoidAsync("resetNorthPitch", JsContainerId, options, eventData);

    /// <summary>
    /// Resizes the map to fit its container dimensions.
    /// Checks if the map container size changed and updates the map if it has changed.
    /// This method must be called after the map's container is resized programmatically or when the map is shown after being initially hidden with CSS.<br/>
    /// Triggers the following events: movestart, move, moveend, and resize.
    /// </summary>
    /// <param name="eventData">
    /// Additional properties to be passed to movestart, move, resize, and moveend events that get triggered as a result of resize.
    /// This can be useful for differentiating the source of an event (for example, user-initiated or programmatically-triggered events).
    /// </param>
    /// <param name="constrainTransform">Whether to constrain the transform.</param>
    public async ValueTask Resize(object? eventData = null, bool constrainTransform = true) =>
        await InvokeMapJsVoidAsync("resize", JsContainerId, eventData, constrainTransform);

    /// <summary>
    /// Rotates the map to the specified bearing.
    /// </summary>
    /// <param name="bearing">The target bearing.</param>
    /// <param name="options">Optional animation options.</param>
    /// <param name="eventData">Optional event data.</param>
    public async ValueTask RotateTo(double bearing, EaseToOptions? options = null, object? eventData = null) =>
        await InvokeMapJsVoidAsync("rotateTo", JsContainerId, bearing, options, eventData);

    /// <summary>
    /// Sets the map's bearing (rotation).
    /// </summary>
    /// <param name="bearing">The bearing in degrees.</param>
    /// <param name="eventData">Optional event data.</param>
    public async ValueTask SetBearing(double bearing, object? eventData = null) =>
        await InvokeMapJsVoidAsync("setBearing", JsContainerId, bearing, eventData);

    /// <summary>
    /// Sets the map's geographical center.
    /// </summary>
    /// <param name="center">The geographical center coordinates [longitude, latitude].</param>
    /// <param name="eventData">Optional event data.</param>
    public async ValueTask SetCenter(LngLat center, object? eventData = null) =>
        await InvokeMapJsVoidAsync("setCenter", JsContainerId, center, eventData);

    /// <summary>
    /// Sets whether the map's center is clamped to the ground.
    /// </summary>
    /// <param name="centerClampedToGround">Whether to clamp the map's center to the ground.</param>
    public async ValueTask SetCenterClampedToGround(bool centerClampedToGround) =>
        await InvokeMapJsVoidAsync("setCenterClampedToGround", JsContainerId, centerClampedToGround);

    /// <summary>
    /// Sets the elevation of the map's center point.
    /// </summary>
    /// <param name="elevation">The elevation in meters.</param>
    /// <param name="eventData">Optional event data.</param>
    public async ValueTask SetCenterElevation(double elevation, object? eventData = null) =>
        await InvokeMapJsVoidAsync("setCenterElevation", JsContainerId, elevation, eventData);

    /// <summary>
    /// Updates the state of a specific feature on the map.
    /// </summary>
    /// <param name="feature">The feature identifier object.</param>
    /// <param name="state">The state properties to apply to the feature.</param>
    public async ValueTask SetFeatureState(FeatureIdentifier feature, object state)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("setFeatureState", feature, state);
            return;
        }

        await InvokeMapJsVoidAsync("setFeatureState", JsContainerId, feature, state);
    }

    /// <summary>
    /// Updates feature state using a typed <see cref="FeatureState"/> dictionary.
    /// </summary>
    public ValueTask SetFeatureState(FeatureIdentifier feature, FeatureState state) =>
        SetFeatureState(feature, (object)state);

    public async ValueTask SetGlobalStateProperty(string propertyName, object value) =>
        await InvokeMapJsVoidAsync("setGlobalStateProperty", JsContainerId, propertyName, value);

    /// <summary>
    /// Sets the filter for the specified style layer.
    /// </summary>
    /// <remarks>
    /// Filters control which features a style layer renders from its source.
    /// Any feature for which the filter expression evaluates to <c>true</c> will be rendered on the map.
    /// Those that are <c>false</c> will be hidden.
    /// Use <c>SetFilter</c> to show a subset of your source data.
    /// To clear the filter, pass <c>null</c> or omit the second parameter.
    /// </remarks>
    /// <param name="layerId">
    /// The ID of the layer to apply the filter to.
    /// </param>
    /// <param name="filter">
    /// The filter, conforming to the MapLibre Style Specification's filter definition.
    /// If <c>null</c> is provided, the function removes any existing filter from the layer.
    /// </param>
    /// <param name="options">
    /// Optional. An options object for configuring style setting behavior.
    /// </param>
    public async ValueTask SetFilter(string layerId, object? filter, StyleSetterOptions? options = null)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("setFilter", layerId, filter, options);
            return;
        }

        await InvokeMapJsVoidAsync("setFilter", JsContainerId, layerId, filter, options);
    }

    /// <summary>
    /// Sets a typed style-spec <see cref="FilterSpecification"/> on a layer.
    /// </summary>
    public ValueTask SetFilter(string layerId, FilterSpecification? filter, StyleSetterOptions? options = null) =>
        SetFilter(layerId, filter?.Expression, options);

    /// <summary>
    /// Sets the value of a layout property in the specified style layer.
    /// </summary>
    /// <param name="layerId">
    /// The ID of the layer to set the layout property in.</param>
    /// <param name="name">
    /// The name of the layout property to set.</param>
    /// <param name="value">
    /// The value of the layout property. Must be of a type appropriate for the property, as defined in the MapLibre Style Specification.</param>
    /// <param name="options"></param>
    /// Optional. An options object for configuring style setting behavior.
    public async ValueTask SetLayoutProperty(string layerId, string name, object value, StyleSetterOptions? options = null)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("setLayoutProperty", layerId, name, value, options);
            return;
        }

        await InvokeMapJsVoidAsync("setLayoutProperty", JsContainerId, layerId, name, value, options);
    }

    /// <summary>
    /// Sets multiple layout properties on a style layer in one round-trip.
    /// </summary>
    public async ValueTask SetLayoutProperties(
        string layerId,
        IReadOnlyDictionary<string, object> properties,
        StyleSetterOptions? options = null)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("setLayoutProperties", layerId, properties, options);
            return;
        }

        await InvokeMapJsVoidAsync("setLayoutProperties", JsContainerId, layerId, properties, options);
    }

    /// <summary>
    /// Sets the value of a paint property in the specified style layer.
    /// </summary>
    /// <param name="layerId">The ID of the layer to set the paint property in.</param>
    /// <param name="name">The name of the paint property to set.</param>
    /// <param name="value">The value of the paint property.</param>
    /// <param name="options">Optional style setter options.</param>
    public async ValueTask SetPaintProperty(string layerId, string name, object value, StyleSetterOptions? options = null)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("setPaintProperty", layerId, name, value, options);
            return;
        }

        await InvokeMapJsVoidAsync("setPaintProperty", JsContainerId, layerId, name, value, options);
    }

    /// <summary>
    /// Sets multiple paint properties on a style layer in one round-trip.
    /// </summary>
    public async ValueTask SetPaintProperties(
        string layerId,
        IReadOnlyDictionary<string, object> properties,
        StyleSetterOptions? options = null)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("setPaintProperties", layerId, properties, options);
            return;
        }

        await InvokeMapJsVoidAsync("setPaintProperties", JsContainerId, layerId, properties, options);
    }

    /// <summary>
    /// Sets the map's projection configuration, which determines how geographic coordinates are projected to the screen.
    /// </summary>
    /// <param name="projection">
    /// The projection specification to apply. This can be a string (e.g., <c>"mercator"</c>),
    /// a dynamic expression (e.g., based on zoom), or a custom projection definition.
    /// </param>
    public async ValueTask SetProjection(ProjectionSpecification projection)
    {
        if (_bulkTransaction is not null)
        {
            _bulkTransaction.Add("setProjection", projection);
            return;
        }

        await InvokeMapJsVoidAsync("setProjection", JsContainerId, projection);
    }

    /// <summary>
    /// Sets a zoom level for the map.
    /// </summary>
    /// <param name="zoom">The desired zoom level (0вЂ“20).</param>
    /// <param name="eventData">Optional event data.</param>
    public async ValueTask SetZoom(double zoom, object? eventData = null) =>
        await InvokeMapJsVoidAsync("setZoom", JsContainerId, zoom, eventData);

    /// <summary>
    /// Sets the map's pitch angle in degrees.
    /// </summary>
    public async ValueTask SetPitch(double pitch, object? eventData = null) =>
        await InvokeMapJsVoidAsync("setPitch", JsContainerId, pitch, eventData);

    /// <summary>
    /// Sets the map's roll angle in degrees.
    /// </summary>
    public async ValueTask SetRoll(double roll, object? eventData = null) =>
        await InvokeMapJsVoidAsync("setRoll", JsContainerId, roll, eventData);

    /// <summary>
    /// Sets the padding in pixels around the viewport.
    /// </summary>
    public async ValueTask SetPadding(PaddingOptions padding, object? eventData = null) =>
        await InvokeMapJsVoidAsync("setPadding", JsContainerId, padding, eventData);

    /// <summary>
    /// Sets the map's maximum zoom level.
    /// </summary>
    public async ValueTask SetMaxZoom(double maxZoom) =>
        await InvokeMapJsVoidAsync("setMaxZoom", JsContainerId, maxZoom);

    /// <summary>
    /// Sets the map's minimum zoom level.
    /// </summary>
    public async ValueTask SetMinZoom(double minZoom) =>
        await InvokeMapJsVoidAsync("setMinZoom", JsContainerId, minZoom);

    /// <summary>
    /// Sets the map's maximum pitch angle.
    /// </summary>
    public async ValueTask SetMaxPitch(double maxPitch) =>
        await InvokeMapJsVoidAsync("setMaxPitch", JsContainerId, maxPitch);

    /// <summary>
    /// Sets the map's minimum pitch angle.
    /// </summary>
    public async ValueTask SetMinPitch(double minPitch) =>
        await InvokeMapJsVoidAsync("setMinPitch", JsContainerId, minPitch);

    /// <summary>
    /// Sets whether multiple copies of the world are rendered side by side.
    /// </summary>
    public async ValueTask SetRenderWorldCopies(bool renderWorldCopies) =>
        await InvokeMapJsVoidAsync("setRenderWorldCopies", JsContainerId, renderWorldCopies);

    /// <summary>
    /// Sets the map's vertical field of view in degrees.
    /// </summary>
    public async ValueTask SetVerticalFieldOfView(double fov, object? eventData = null) =>
        await InvokeMapJsVoidAsync("setVerticalFieldOfView", JsContainerId, fov, eventData);

    /// <summary>
    /// Sets the map's glyph source URL.
    /// </summary>
    public async ValueTask SetGlyphs(string glyphsUrl, StyleSetterOptions? options = null) =>
        await InvokeMapJsVoidAsync("setGlyphs", JsContainerId, glyphsUrl, options);

    /// <summary>
    /// Snaps the map so that north is up when bearing is close enough to north.
    /// </summary>
    public async ValueTask SnapToNorth(AnimationOptions? options = null, object? eventData = null) =>
        await InvokeMapJsVoidAsync("snapToNorth", JsContainerId, options, eventData);

    /// <summary>
    /// Triggers rendering of a single frame. Useful with custom layers.
    /// </summary>
    public async ValueTask TriggerRepaint() =>
        await InvokeMapJsVoidAsync("triggerRepaint", JsContainerId);

    /// <summary>
    /// Waits until the map is idle (or <paramref name="timeoutMs"/> elapses).
    /// </summary>
    public async ValueTask WaitForIdle(int timeoutMs = 3000) =>
        await InvokeMapJsVoidAsync("waitForIdle", JsContainerId, timeoutMs);

    /// <summary>
    /// Captures the map canvas as a PNG (or other) data URL after waiting for idle.
    /// </summary>
    public async ValueTask<string> CaptureCanvasDataUrl(
        int idleTimeoutMs = 3000,
        int renderTimeoutMs = 2500,
        string mimeType = "image/png") =>
        await InvokeMapJsAsync<string>(
            "captureCanvasDataUrl",
            JsContainerId,
            new
            {
                idleTimeoutMs,
                renderTimeoutMs,
                mimeType
            });

    /// <summary>
    /// Adjusts the map's style to a new configuration or URL.
    /// When <paramref name="options"/>.<see cref="SetStyleOptions.Diff"/> is <c>true</c> and
    /// <paramref name="style"/> is a JSON object, MapLibre diffs the style and emits <c>style.load</c>
    /// (see <see cref="OnStyleLoad"/>).
    /// </summary>
    /// <param name="style">The style configuration object or URL.</param>
    /// <param name="options">Optional parameters for the style application.</param>
    public async ValueTask SetStyle(OneOf<JsonObject, string> style, SetStyleOptions? options = null)
    {
        // Resolve to a concrete value before crossing into JS interop - a bare OneOf<T1,T2> argument
        // has no [JsonConverter] to guide it (that only applies to model properties, not interop
        // parameters). SetSourceData resolves its OneOf the same way.
        if (_bulkTransaction is not null)
        {
            object resolved = style.Match<object>(styleObject => styleObject, styleUrl => styleUrl);
            _bulkTransaction.Add("setStyle", resolved, options);
            return;
        }

        await style.Match(
            styleObject => InvokeMapJsVoidAsync("setStyle", JsContainerId, styleObject, options),
            styleUrl => InvokeMapJsVoidAsync("setStyle", JsContainerId, styleUrl, options));
    }

    /// <summary>
    /// Applies a typed <see cref="StyleSpecification"/> document.
    /// </summary>
    public ValueTask SetStyle(StyleSpecification style, SetStyleOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(style);
        return SetStyle(OneOf<JsonObject, string>.FromT0(style.ToJsonObject()), options);
    }

    /// <summary>
    /// Stops any animated transition currently underway on the map.
    /// </summary>
    public async ValueTask Stop() =>
        await InvokeMapJsVoidAsync("stop", JsContainerId);

    /// <summary>
    /// Converts pixel coordinates to geographical coordinates.
    /// </summary>
    /// <param name="point">The pixel coordinates [x, y].</param>
    /// <returns>Geographical coordinates [longitude, latitude].</returns>
    public async ValueTask<object> Unproject(PointLike point) =>
        await InvokeMapJsAsync<object>("unproject", JsContainerId, point);

    /// <summary>
    /// Updates an existing image in the map's sprite.
    /// </summary>
    /// <param name="id">The image ID.</param>
    /// <param name="image">The new image data to update, as returned by <see cref="LoadImage"/>.</param>
    public async ValueTask UpdateImage(string id, IJSObjectReference image)
    {
        await InvokeMapJsVoidAsync("updateImage", JsContainerId, id, image);
    }

    /// <summary>
    /// Increases the map's zoom level by 1.
    /// Triggers the following events: movestart, move, moveend, zoomstart, zoom, and zoomend
    /// </summary>
    /// <param name="options">Animation options object (optional).</param>
    /// <param name="eventData">Additional event data (optional).</param>
    public async ValueTask ZoomIn(AnimationOptions? options = null, object? eventData = null)
    {
        await InvokeMapJsVoidAsync("zoomIn", JsContainerId, options, eventData);
    }

    /// <summary>
    /// Decreases the map's zoom level by 1.
    /// </summary>
    /// <param name="options">Animation options object (optional).</param>
    /// <param name="eventData">Additional event data (optional).</param>
    public async ValueTask ZoomOut(AnimationOptions? options = null, object? eventData = null)
    {
        await InvokeMapJsVoidAsync("zoomOut", JsContainerId, options, eventData);
    }

    /// <summary>
    /// Zooms the map to a specific zoom level with animation.
    /// </summary>
    /// <param name="zoom">The target zoom level.</param>
    /// <param name="options">Animation options for duration, easing, etc. (optional).</param>
    /// <param name="eventData">Additional event data (optional).</param>
    public async ValueTask ZoomTo(double zoom, EaseToOptions? options = null, object? eventData = null)
    {
        await InvokeMapJsVoidAsync("zoomTo", JsContainerId, zoom, options, eventData);
    }

    /// <summary>
    /// Creates a popup on the map and returns a handle for further manipulation.
    /// </summary>
    public async Task<MapPopup> AddPopup(PopupOptions options, LngLat lngLat, PopupContent content, Guid? popupId = null)
    {
        var id = popupId ?? Guid.NewGuid();
        await InvokeMapJsVoidAsync("createPopup", JsContainerId, id, options, lngLat, content);
        var handle = new MapPopup(this, id);
        _popups[id] = handle;
        return handle;
    }

    /// <summary>
    /// Creates a popup with HTML content at the given coordinates.
    /// </summary>
    public Task<MapPopup> AddPopup(PopupOptions options, LngLat lngLat, string html, Guid? popupId = null) =>
        AddPopup(options, lngLat, new PopupContent { Html = html }, popupId);

    /// <summary>
    /// Returns a previously created popup handle.
    /// </summary>
    public MapPopup? GetPopup(Guid popupId) =>
        _popups.GetValueOrDefault(popupId);

    /// <summary>
    /// Disables all rotation functionality.
    /// </summary>
    public async ValueTask DisableRotation()
    {
        await InvokeMapJsVoidAsync("disableRotation", JsContainerId);
    }

    /// <summary>
    /// Enables or disables a MapLibre interaction handler.
    /// </summary>
    public ValueTask SetInteractionHandlerEnabledAsync(MapInteractionHandler handler, bool enabled) =>
        InvokeMapJsVoidAsync(
            "setInteractionHandlerEnabled",
            JsContainerId,
            ToHandlerName(handler),
            enabled);

    /// <summary>
    /// Returns whether the given interaction handler is enabled.
    /// </summary>
    public ValueTask<bool> IsInteractionHandlerEnabledAsync(MapInteractionHandler handler) =>
        InvokeMapJsAsync<bool>(
            "isInteractionHandlerEnabled",
            JsContainerId,
            ToHandlerName(handler));

    /// <summary>
    /// Returns enablement state for all standard interaction handlers.
    /// </summary>
    public ValueTask<MapInteractionHandlersState> GetInteractionHandlersStateAsync() =>
        InvokeMapJsAsync<MapInteractionHandlersState>("getInteractionHandlersState", JsContainerId);

    /// <summary>
    /// Enables or disables cooperative gestures (Ctrl/Cmd + scroll on desktop, two-finger pan on mobile).
    /// </summary>
    public ValueTask SetCooperativeGesturesAsync(bool enabled) =>
        InvokeMapJsVoidAsync("setCooperativeGestures", JsContainerId, enabled);

    /// <summary>
    /// Returns whether cooperative gestures are currently enabled.
    /// </summary>
    public ValueTask<bool> IsCooperativeGesturesEnabledAsync() =>
        InvokeMapJsAsync<bool>("isCooperativeGesturesEnabled", JsContainerId);

    /// <summary>
    /// Updates an <c>image</c> source URL and optional coordinates.
    /// </summary>
    public ValueTask UpdateImageSourceAsync(string sourceId, UpdateImageSourceOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        ArgumentNullException.ThrowIfNull(options);
        return InvokeMapJsVoidAsync("updateImageSource", JsContainerId, sourceId, options);
    }

    /// <summary>
    /// Updates an <c>image</c> source from an already-decoded image (MapLibre 6.1+), skipping a network fetch.
    /// </summary>
    public ValueTask UpdateImageSourceWithImageAsync(
        string sourceId,
        IJSObjectReference image,
        IReadOnlyList<IReadOnlyList<double>>? coordinates = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        ArgumentNullException.ThrowIfNull(image);
        return InvokeMapJsVoidAsync(
            "updateImageSource",
            JsContainerId,
            sourceId,
            new { image, coordinates });
    }

    /// <summary>
    /// Sets whether a raster tile source premultiplies alpha (MapLibre 6+).
    /// </summary>
    public ValueTask SetRasterPremultiplyAlphaAsync(string sourceId, bool premultiplyAlpha)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        return InvokeMapJsVoidAsync("setRasterPremultiplyAlpha", JsContainerId, sourceId, premultiplyAlpha);
    }

    /// <summary>
    /// Sets the warp mode of an image source (MapLibre <c>ImageSource.setWarp</c>, 6.5+).
    /// </summary>
    public ValueTask SetSourceWarpAsync(string sourceId, ImageSourceWarp warp)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        return InvokeMapJsVoidAsync("setSourceWarp", JsContainerId, sourceId, warp);
    }

    /// <summary>
    /// Returns the warp mode of an image source (MapLibre <c>ImageSource.getWarp</c>, 6.5+).
    /// </summary>
    public ValueTask<ImageSourceWarp?> GetSourceWarpAsync(string sourceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        return InvokeMapJsAsync<ImageSourceWarp?>("getSourceWarp", JsContainerId, sourceId);
    }

    /// <summary>
    /// Sets corner coordinates for an image, video, or canvas source (TL, TR, BR, BL).
    /// </summary>
    public ValueTask SetSourceCoordinatesAsync(string sourceId, IReadOnlyList<IReadOnlyList<double>> coordinates)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        ArgumentNullException.ThrowIfNull(coordinates);
        return InvokeMapJsVoidAsync("setSourceCoordinates", JsContainerId, sourceId, coordinates);
    }

    /// <summary>
    /// Returns the HTML video element for a video source.
    /// </summary>
    public ValueTask<IJSObjectReference> GetVideoSourceElementAsync(string sourceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        return InvokeMapJsAsync<IJSObjectReference>("getVideoSourceElement", JsContainerId, sourceId);
    }

    /// <summary>
    /// Starts copying frames from a canvas source each animation frame.
    /// </summary>
    public ValueTask PlayCanvasSourceAsync(string sourceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        return InvokeMapJsVoidAsync("playCanvasSource", JsContainerId, sourceId);
    }

    /// <summary>
    /// Pauses canvas source animation (map keeps the last copied frame).
    /// </summary>
    public ValueTask PauseCanvasSourceAsync(string sourceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        return InvokeMapJsVoidAsync("pauseCanvasSource", JsContainerId, sourceId);
    }

    /// <summary>
    /// Updates GeoJSON clustering options without recreating the source.
    /// </summary>
    public ValueTask SetClusterOptionsAsync(string sourceId, SetClusterOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        ArgumentNullException.ThrowIfNull(options);
        return InvokeMapJsVoidAsync("setClusterOptions", JsContainerId, sourceId, options);
    }

    /// <summary>
    /// Returns the current cluster options for a GeoJSON source (MapLibre 6.1+).
    /// </summary>
    public ValueTask<SetClusterOptions> GetClusterOptionsAsync(string sourceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        return InvokeMapJsAsync<SetClusterOptions>("getClusterOptions", JsContainerId, sourceId);
    }

    /// <summary>
    /// Returns the GeoJSON currently held by a GeoJSON source.
    /// </summary>
    public ValueTask<JsonElement> GetGeoJsonDataAsync(string sourceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        return InvokeMapJsAsync<JsonElement>("getGeoJsonData", JsContainerId, sourceId);
    }

    /// <summary>
    /// Returns bounds for a GeoJSON source.
    /// </summary>
    public ValueTask<LngLatBounds?> GetGeoJsonBoundsAsync(string sourceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        return InvokeMapJsAsync<LngLatBounds?>("getGeoJsonBounds", JsContainerId, sourceId);
    }

    /// <summary>
    /// Disables double-click/double-tap zoom and tap-then-drag-vertical zoom.
    /// Use while editing geometries with terra-draw so those gestures do not
    /// conflict with vertex dragging. Pinch and scroll-wheel zoom remain enabled.
    /// </summary>
    public async ValueTask DisableMapZoomGesturesAsync()
    {
        await InvokeMapJsVoidAsync("disableMapZoomGestures", JsContainerId);
    }

    /// <summary>
    /// Re-enables the zoom gestures disabled by <see cref="DisableMapZoomGesturesAsync"/>.
    /// </summary>
    public async ValueTask EnableMapZoomGesturesAsync()
    {
        await InvokeMapJsVoidAsync("enableMapZoomGestures", JsContainerId);
    }

    private static string ToHandlerName(MapInteractionHandler handler) =>
        handler switch
        {
            MapInteractionHandler.DragPan => "dragPan",
            MapInteractionHandler.DragRotate => "dragRotate",
            MapInteractionHandler.ScrollZoom => "scrollZoom",
            MapInteractionHandler.BoxZoom => "boxZoom",
            MapInteractionHandler.DoubleClickZoom => "doubleClickZoom",
            MapInteractionHandler.Keyboard => "keyboard",
            MapInteractionHandler.TouchZoomRotate => "touchZoomRotate",
            MapInteractionHandler.TouchPitch => "touchPitch",
            MapInteractionHandler.CooperativeGestures => "cooperativeGestures",
            _ => throw new ArgumentOutOfRangeException(nameof(handler), handler, null)
        };

    #endregion

    #region Marker and Popup

    /// <summary>
    /// Adds a new marker to the map and returns a handle for further manipulation.
    /// </summary>
    public async Task<MapMarker> AddMarker(MarkerOptions options, LngLat position, Guid? markerId = null)
    {
        var id = markerId ?? Guid.NewGuid();
        await InvokeMapJsVoidAsync("createMarker", JsContainerId, id, options, position);
        var marker = new MapMarker(this, id);
        _markers[id] = marker;
        return marker;
    }

    /// <summary>
    /// Returns a previously created marker handle.
    /// </summary>
    public MapMarker? GetMarker(Guid markerId) =>
        _markers.GetValueOrDefault(markerId);

    /// <summary>
    /// Removes a marker from the map by its unique identifier.
    /// </summary>
    public Task RemoveMarker(Guid markerId) =>
        RemoveMarkerInternalAsync(markerId).AsTask();

    internal async ValueTask RemoveMarkerInternalAsync(Guid markerId)
    {
        _markers.TryRemove(markerId, out _);
        await InvokeMapJsVoidAsync("removeMarker", markerId);
    }

    /// <summary>
    /// Moves a marker on the map.
    /// </summary>
    public async Task MoveMarker(Guid markerId, LngLat position) =>
        await InvokeMapJsVoidAsync("moveMarker", markerId, position);

    internal async ValueTask RemovePopupInternalAsync(Guid popupId)
    {
        _popups.TryRemove(popupId, out _);
        await InvokeMapJsVoidAsync("removePopup", popupId);
    }

    internal async ValueTask<T?> InvokeMarkerAsync<T>(Guid markerId, string method, params object?[] args) =>
        await InvokeMapJsAsync<T?>("invokeMarker", markerId.ToString(), method, args);

    internal async ValueTask InvokeMarkerVoidAsync(Guid markerId, string method, params object?[] args)
    {
        await InvokeMapJsVoidAsync("invokeMarker", markerId.ToString(), method, args);
    }

    internal async ValueTask<T?> InvokePopupAsync<T>(Guid popupId, string method, params object?[] args) =>
        await InvokeMapJsAsync<T?>("invokePopup", popupId.ToString(), method, args);

    internal async ValueTask InvokePopupVoidAsync(Guid popupId, string method, params object?[] args)
    {
        await InvokeMapJsVoidAsync("invokePopup", popupId.ToString(), method, args);
    }

    internal Task<Listener> AddMarkerListenerAsync(Guid markerId, string eventName, Action<MapMarkerEvent> handler) =>
        AddMarkerListenerInternal(markerId, eventName, handler);

    internal Task<Listener> AddMarkerAsyncListenerAsync(Guid markerId, string eventName, Func<MapMarkerEvent, Task> handler) =>
        AddMarkerListenerInternal(markerId, eventName, handler);

    internal Task<Listener> AddPopupListenerAsync(Guid popupId, string eventName, Action<MapMarkerEvent> handler) =>
        AddPopupListenerInternal(popupId, eventName, handler);

    internal Task<Listener> AddPopupAsyncListenerAsync(Guid popupId, string eventName, Func<MapMarkerEvent, Task> handler) =>
        AddPopupListenerInternal(popupId, eventName, handler);

    private async Task<Listener> AddMarkerListenerInternal(Guid markerId, string eventName, Delegate handler)
    {
        var callback = new CallbackHandler(
            _jsModule,
            string.Empty,
            eventName,
            handler,
            typeof(MapMarkerEvent),
            "markerOff",
            CallbackHandler.CreateTypedInvoker<MapMarkerEvent>(handler));
        callback.IsMapScoped = false;
        var reference = DotNetObjectReference.Create(callback);
        var listenerId = await InvokeMapJsAsync<string>("markerOn", markerId.ToString(), eventName, reference);
        callback.Attach(reference, listenerId, id => _listeners.TryRemove(id, out _));
        _listeners[listenerId] = callback;
        return new Listener(callback);
    }

    private async Task<Listener> AddPopupListenerInternal(Guid popupId, string eventName, Delegate handler)
    {
        var callback = new CallbackHandler(
            _jsModule,
            string.Empty,
            eventName,
            handler,
            typeof(MapMarkerEvent),
            "popupOff",
            CallbackHandler.CreateTypedInvoker<MapMarkerEvent>(handler));
        callback.IsMapScoped = false;
        var reference = DotNetObjectReference.Create(callback);
        var listenerId = await InvokeMapJsAsync<string>("popupOn", popupId.ToString(), eventName, reference);
        callback.Attach(reference, listenerId, id => _listeners.TryRemove(id, out _));
        _listeners[listenerId] = callback;
        return new Listener(callback);
    }

    public async Task CreateCurrentLocationMarker(MarkerOptions options, LngLat position) =>
        await InvokeMapJsVoidAsync("createCurrentLocationMarker", JsContainerId, options, position);

    public async Task MoveCurrentLocationMarker(LngLat position) =>
        await InvokeMapJsVoidAsync("moveCurrentLocationMarker", JsContainerId, position);

    public async Task RemoveCurrentLocationMarker() =>
        await InvokeMapJsVoidAsync("removeCurrentLocationMarker", JsContainerId);

    #endregion

    public async ValueTask RefreshTiles(string sourceId, TileId[]? tileIds = null)
    {
        if (tileIds is null)
        {
            await InvokeMapJsVoidAsync("refreshTiles", JsContainerId, sourceId);
        }
        else
        {
            await InvokeMapJsVoidAsync("refreshTileIDs", JsContainerId, sourceId, tileIds);
        }
    }

    #region Bulk Transaction

    /// <summary>
    /// Starts an explicit bulk transaction. Map mutations issued until <see cref="Commit"/> are collected and
    /// applied in call order, with idempotent updates coalesced into one JavaScript round-trip per segment.
    /// </summary>
    /// <remarks>
    /// Mutations are deferred: read methods (<c>Get*</c>, <c>Query*</c>, <c>Is*</c>) inside the transaction
    /// return the state from before the transaction started.
    /// </remarks>
    /// <exception cref="InvalidOperationException"> If a bulk transaction is already in progress. </exception>
    public void StartTransaction()
    {
        if (_explicitTransaction)
        {
            throw new InvalidOperationException("A bulk transaction is already in progress.");
        }

        _explicitTransaction = true;
        _transactionSteps.Clear();
        _bulkTransaction ??= new BulkTransaction();
    }

    /// <summary>
    /// Commits the bulk transaction, applying all enqueued operations to the map. If an operation fails, the
    /// remaining operations still run and the failure is rethrown afterwards.
    /// </summary>
    /// <exception cref="InvalidOperationException">If no bulk transaction is in progress. </exception>
    public async ValueTask Commit()
    {
        if (!_explicitTransaction)
        {
            throw new InvalidOperationException("No bulk transaction is in progress.");
        }

        _explicitTransaction = false;
        await CommitExplicitTransactionAsync();
    }

    #endregion

}
