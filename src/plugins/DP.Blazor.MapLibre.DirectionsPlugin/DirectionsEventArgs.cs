using System.Text.Json;
using System.Text.Json.Serialization;
using DP.Blazor.MapLibre.Models;

namespace DP.Blazor.MapLibre.DirectionsPlugin;

/// <summary>
/// Base payload of a directions event.
/// </summary>
public record DirectionsEventArgs
{
    /// <summary>Upstream event name, for example <c>addwaypoint</c>.</summary>
    [JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;

    /// <summary>
    /// Whether the upstream event was canceled through <c>preventDefault()</c>. Always
    /// <see langword="false"/> for events delivered by this wrapper: the payload is created before
    /// listeners returned by <see cref="DirectionsPlugin.AddEventListenerAsync{T}"/> run, and those
    /// listeners cannot cancel the upstream action.
    /// </summary>
    [JsonPropertyName("defaultPrevented")]
    public bool DefaultPrevented { get; init; }
}

/// <summary>
/// Payload of waypoint events: <see cref="DirectionsEventType.AddWaypoint"/>,
/// <see cref="DirectionsEventType.BeforeAddWaypoint"/>, <see cref="DirectionsEventType.RemoveWaypoint"/>,
/// <see cref="DirectionsEventType.BeforeRemoveWaypoint"/>, <see cref="DirectionsEventType.MoveWaypoint"/>
/// and <see cref="DirectionsEventType.BeforeMoveWaypoint"/>.
/// </summary>
public sealed record DirectionsWaypointEventArgs : DirectionsEventArgs
{
    /// <summary>Index of the affected waypoint.</summary>
    [JsonPropertyName("index")]
    public int? Index { get; init; }

    /// <summary>Coordinate of the added waypoint (add events only).</summary>
    [JsonPropertyName("coordinates")]
    public LngLat? Coordinates { get; init; }

    /// <summary>Coordinate the waypoint was moved from (move events only).</summary>
    [JsonPropertyName("initialCoordinates")]
    public LngLat? InitialCoordinates { get; init; }

    /// <summary>Coordinate the waypoint was moved to (the <c>movewaypoint</c> event only).</summary>
    [JsonPropertyName("newCoordinates")]
    public LngLat? NewCoordinates { get; init; }
}

/// <summary>Payload of <see cref="DirectionsEventType.BeforeCreateHoverpoint"/>.</summary>
public sealed record DirectionsHoverpointEventArgs : DirectionsEventArgs
{
    /// <summary>Index of the snappoint after which the hoverpoint is about to be added.</summary>
    [JsonPropertyName("departSnappointIndex")]
    public int? DepartSnappointIndex { get; init; }
}

/// <summary>Payload of <see cref="DirectionsEventType.FetchRoutesEnd"/>.</summary>
public sealed record DirectionsRoutingEventArgs : DirectionsEventArgs
{
    /// <summary>
    /// Raw routing-provider response (<c>Directions</c> in the upstream API). Absent when the request failed.
    /// </summary>
    [JsonPropertyName("directions")]
    public JsonElement? Directions { get; init; }
}
