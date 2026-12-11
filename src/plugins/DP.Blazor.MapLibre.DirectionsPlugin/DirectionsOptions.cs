using System.Text.Json.Serialization;
using DP.Blazor.MapLibre.Models.Layers;

namespace DP.Blazor.MapLibre.DirectionsPlugin;

/// <summary>
/// Configuration for <see cref="DirectionsPlugin"/>.
/// Mirrors the
/// <see href="https://github.com/maplibre/maplibre-gl-directions">maplibre-gl-directions</see> configuration.
/// </summary>
public sealed record DirectionsOptions
{
    /// <summary>
    /// OSRM- or Mapbox Directions API-compatible routing endpoint.
    /// Upstream default: <c>https://router.project-osrm.org/route/v1</c>.
    /// </summary>
    [JsonPropertyName("api")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Api { get; init; }

    /// <summary>
    /// Routing profile understood by the provider. Upstream default: <c>driving</c>.
    /// Mapbox example: <c>mapbox/driving-traffic</c>.
    /// </summary>
    [JsonPropertyName("profile")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Profile { get; init; }

    /// <summary>
    /// Request payload parameters passed along with routing requests, for example
    /// <c>{ ["overview"] = "full", ["steps"] = "true" }</c>.
    /// </summary>
    [JsonPropertyName("requestOptions")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, string>? RequestOptions { get; init; }

    /// <summary>Timeout in milliseconds after which an unresolved routing request is aborted.</summary>
    [JsonPropertyName("requestTimeout")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? RequestTimeout { get; init; }

    /// <summary>
    /// Whether to send a POST instead of a GET request. Supported by the Mapbox Directions API only.
    /// </summary>
    [JsonPropertyName("makePostRequest")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? MakePostRequest { get; init; }

    /// <summary>
    /// Source name used by the instance and as the default layer name prefix.
    /// Upstream default: <c>maplibre-gl-directions</c>.
    /// </summary>
    [JsonPropertyName("sourceName")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SourceName { get; init; }

    /// <summary>
    /// Replaces the default layers. When omitted, the upstream default layers are created from
    /// <see cref="PointsScalingFactor"/> and <see cref="LinesScalingFactor"/>.
    /// </summary>
    [JsonPropertyName("layers")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<Layer>? Layers { get; init; }

    /// <summary>Scaling factor for the default waypoint and snappoint dimensions. Upstream default: <c>1</c>.</summary>
    [JsonPropertyName("pointsScalingFactor")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? PointsScalingFactor { get; init; }

    /// <summary>Scaling factor for the default route line dimensions. Upstream default: <c>1</c>.</summary>
    [JsonPropertyName("linesScalingFactor")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? LinesScalingFactor { get; init; }

    /// <summary>Layer ids that represent interactive waypoints.</summary>
    [JsonPropertyName("sensitiveWaypointLayers")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? SensitiveWaypointLayers { get; init; }

    /// <summary>Layer ids that represent interactive snappoints.</summary>
    [JsonPropertyName("sensitiveSnappointLayers")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? SensitiveSnappointLayers { get; init; }

    /// <summary>Layer ids that represent the interactive selected route line.</summary>
    [JsonPropertyName("sensitiveRoutelineLayers")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? SensitiveRoutelineLayers { get; init; }

    /// <summary>Layer ids that represent interactive alternative route lines.</summary>
    [JsonPropertyName("sensitiveAltRoutelineLayers")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? SensitiveAltRoutelineLayers { get; init; }

    /// <summary>
    /// Minimum pointer travel, in pixels, for a drag to be respected. Upstream default: <c>10</c>.
    /// </summary>
    [JsonPropertyName("dragThreshold")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? DragThreshold { get; init; }

    /// <summary>Whether the route updates while a waypoint is dragged instead of only on drop.</summary>
    [JsonPropertyName("refreshOnMove")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? RefreshOnMove { get; init; }

    /// <summary>Whether waypoint bearings are supported. Upstream default: <see langword="false"/>.</summary>
    [JsonPropertyName("bearings")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Bearings { get; init; }
}

/// <summary>
/// Bearing of a waypoint: the direction the route should leave or enter the waypoint,
/// with the allowed tolerance in degrees.
/// </summary>
public sealed record DirectionsWaypointBearing
{
    /// <summary>Bearing in degrees.</summary>
    [JsonPropertyName("bearing")]
    public double Bearing { get; init; }

    /// <summary>Tolerance in degrees.</summary>
    [JsonPropertyName("tolerance")]
    public double Tolerance { get; init; }
}
