namespace DP.Blazor.MapLibre.DirectionsPlugin;

/// <summary>
/// Events dispatched by the directions instance.
/// See <see href="https://github.com/maplibre/maplibre-gl-directions">maplibre-gl-directions</see>.
/// </summary>
public enum DirectionsEventType
{
    /// <summary>Fired after a waypoint has been added and drawn, before routes are re-fetched.</summary>
    AddWaypoint,

    /// <summary>Fired before a waypoint is added. Cancelable upstream (observation only here).</summary>
    BeforeAddWaypoint,

    /// <summary>Fired after a waypoint has been removed and drawn, before routes are re-fetched.</summary>
    RemoveWaypoint,

    /// <summary>Fired before a waypoint is removed. Cancelable upstream (observation only here).</summary>
    BeforeRemoveWaypoint,

    /// <summary>Fired after a waypoint has been moved by dragging.</summary>
    MoveWaypoint,

    /// <summary>Fired before a waypoint is moved by dragging. Cancelable upstream (observation only here).</summary>
    BeforeMoveWaypoint,

    /// <summary>Fired before a hoverpoint is created while dragging a route line. Cancelable upstream.</summary>
    BeforeCreateHoverpoint,

    /// <summary>Fired after waypoints are set programmatically.</summary>
    SetWaypoints,

    /// <summary>Fired after waypoint bearings are rotated.</summary>
    RotateWaypoints,

    /// <summary>Fired when a routing request is about to be made. Cancelable upstream (observation only here).</summary>
    FetchRoutesStart,

    /// <summary>Fired after a routing request has finished, successfully or not.</summary>
    FetchRoutesEnd,
}
