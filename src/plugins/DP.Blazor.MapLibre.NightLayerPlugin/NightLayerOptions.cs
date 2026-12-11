using System.Text.Json.Serialization;

namespace DP.Blazor.MapLibre.NightLayerPlugin;

/// <summary>
/// Configuration for <see cref="NightLayerPlugin"/>.
/// The overlay needs no external JavaScript library: the night hemisphere is drawn as a GeoJSON fill.
/// </summary>
public sealed record NightLayerOptions
{
    /// <summary>
    /// Date used to compute the sun position. When omitted (or <see langword="null"/>), the current
    /// time is used and the terminator follows the clock.
    /// </summary>
    [JsonPropertyName("date")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Date { get; init; }

    /// <summary>Fill color of the night area. Default: <c>#000000</c>.</summary>
    [JsonPropertyName("color")]
    public string Color { get; init; } = "#000000";

    /// <summary>Fill opacity of the night area (0–1). Default: <c>0.55</c>.</summary>
    [JsonPropertyName("opacity")]
    public double Opacity { get; init; } = 0.55;

    /// <summary>
    /// How often the terminator is recomputed, in milliseconds. Default: <c>60000</c>.
    /// Set to <c>0</c> to freeze the overlay; a fixed <see cref="Date"/> also stops the updates.
    /// </summary>
    [JsonPropertyName("updateInterval")]
    public int UpdateInterval { get; init; } = 60000;

    /// <summary>
    /// Optional layer id to insert the night fill below (for example below labels). When omitted,
    /// the overlay is added on top of the style.
    /// </summary>
    [JsonPropertyName("beforeLayerId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BeforeLayerId { get; init; }
}

/// <summary>Subsolar point (the point on Earth where the sun is directly overhead).</summary>
public sealed record NightLayerSubsolarPoint
{
    /// <summary>Longitude in degrees.</summary>
    [JsonPropertyName("lng")]
    public double Longitude { get; init; }

    /// <summary>Latitude in degrees.</summary>
    [JsonPropertyName("lat")]
    public double Latitude { get; init; }
}
