# Directions plugin

The **Directions plugin** draws routes on the map and lets the user add, drag and remove waypoints. It wraps [@maplibre/maplibre-gl-directions](https://github.com/maplibre/maplibre-gl-directions) and works with any OSRM- or Mapbox Directions API-compatible routing provider.

The plugin project lives at `src/plugins/DP.Blazor.MapLibre.DirectionsPlugin`.

## Installation

```shell
dotnet add package DP.Blazor.MapLibre.DirectionsPlugin
```

## Register and attach

The upstream plugin must be created after the map style is loaded. Register the plugin in `OnAfterRenderAsync`, then attach it from `OnLoad`:

```csharp
@using DP.Blazor.MapLibre.DirectionsPlugin
@using DP.Blazor.MapLibre.Models

<MapLibre @ref="_map" Options="_options" OnLoad="OnMapLoad" />

@code {
    private MapLibre _map = new();
    private readonly DirectionsPlugin _directions = new();
    private bool _pendingAttach;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await _map.RegisterPlugin(_directions);

            if (_pendingAttach)
            {
                await AttachAsync();
            }
        }
    }

    private async Task OnMapLoad(EventArgs _)
    {
        if (!_directions.IsInitialized)
        {
            _pendingAttach = true;
            return;
        }

        await AttachAsync();
    }

    private async Task AttachAsync()
    {
        _pendingAttach = false;
        await _directions.AttachAsync(new DirectionsOptions
        {
            Api = "https://router.project-osrm.org/route/v1",
            Profile = "driving",
        });

        await _directions.SetInteractiveAsync(true);
        await _directions.SetWaypointsAsync(
        [
            new LngLat(37.6173, 55.7558),
            new LngLat(37.6208, 55.7490),
        ]);
    }
}
```

The default endpoint is the public OSRM demo server. Use your own provider URL in production.

## Waypoints

| Member | Description |
| --- | --- |
| `SetWaypointsAsync(waypoints, profiles)` | Replaces all waypoints and re-fetches the routes. |
| `AddWaypointAsync(waypoint, index)` | Adds a waypoint and re-fetches the routes. |
| `RemoveWaypointAsync(index)` | Removes a waypoint and re-fetches the routes. |
| `GetWaypointsAsync()` | Returns all waypoints in order. |
| `SetWaypointsBearingsAsync(bearings)` | Sets waypoint bearings (requires `Bearings = true`). |
| `GetWaypointsBearingsAsync()` | Returns waypoint bearings. |
| `ClearAsync()` | Removes waypoints, snappoints and routes from the map. |
| `AbortAsync()` | Aborts the routing request currently in flight. |

## Interaction

| Member | Description |
| --- | --- |
| `SetInteractiveAsync(value)` / `GetInteractiveAsync()` | Allows the user to add, move and remove waypoints. |
| `SetHoverableAsync(value)` / `GetHoverableAsync()` | Highlights features on hover while interaction is disabled. |
| `SetAllowRouteSwitchAsync(value)` / `GetAllowRouteSwitchAsync()` | Allows switching to alternative routes while hovering. |
| `AddLoadingIndicatorAsync(position)` | Adds the optional loading-indicator control. |
| `RemoveLoadingIndicatorAsync()` | Removes the loading-indicator control. |

## Options

`DirectionsOptions` mirrors the upstream configuration:

| Property | Description |
| --- | --- |
| `Api` | Routing endpoint. Upstream default: `https://router.project-osrm.org/route/v1`. |
| `Profile` | Routing profile. Upstream default: `driving`. |
| `RequestOptions` | Extra request parameters, for example `overview=full`, `steps=true`. |
| `RequestTimeout` | Request timeout in milliseconds. |
| `MakePostRequest` | Use POST instead of GET (Mapbox Directions API only). |
| `SourceName` | Source name and default layer prefix. Upstream default: `maplibre-gl-directions`. |
| `Layers` | Replaces the default layers. |
| `PointsScalingFactor` / `LinesScalingFactor` | Scales the default points and lines. |
| `SensitiveWaypointLayers`, `SensitiveSnappointLayers`, `SensitiveRoutelineLayers`, `SensitiveAltRoutelineLayers` | Interactive layer ids. |
| `DragThreshold` | Minimum pointer travel in pixels. Upstream default: `10`. |
| `RefreshOnMove` | Update the route while dragging instead of only on drop. |
| `Bearings` | Enable waypoint bearings support. |

## Events

Subscribe with `AddEventListenerAsync<T>(eventType, handler)`. The returned `Listener` unsubscribes and is released automatically on detach and dispose.

| Event | Payload type |
| --- | --- |
| `AddWaypoint`, `BeforeAddWaypoint`, `RemoveWaypoint`, `BeforeRemoveWaypoint`, `MoveWaypoint`, `BeforeMoveWaypoint` | `DirectionsWaypointEventArgs` |
| `BeforeCreateHoverpoint` | `DirectionsHoverpointEventArgs` |
| `FetchRoutesEnd` | `DirectionsRoutingEventArgs` (`Directions` holds the raw provider response) |
| `SetWaypoints`, `RotateWaypoints`, `FetchRoutesStart` | `DirectionsEventArgs` |

```csharp
private Listener? _routesEnd;

_routesEnd = await _directions.AddEventListenerAsync<DirectionsRoutingEventArgs>(
    DirectionsEventType.FetchRoutesEnd,
    args => Console.WriteLine(args.Directions?.ToString()));
```

Cancelable upstream events (`Before*`, `FetchRoutesStart`) are observed only: the wrapper does not call `preventDefault()`, so the default action always runs.

## Live example

See the [Directions example](./examples/directions.md).
