using System.Text.Json.Serialization;

namespace DP.Blazor.MapLibre.InspectPlugin;

/// <summary>
/// Configuration for <see cref="InspectPlugin"/>.
/// Mirrors the <see href="https://github.com/geoql/maplibre-gl-inspect">maplibre-gl-inspect</see> options.
/// </summary>
/// <remarks>
/// Function options of the upstream control (<c>assignLayerColor</c>, <c>buildInspectStyle</c>,
/// <c>renderPopup</c>, <c>toggleCallback</c>) are not serializable. Use
/// <see cref="InspectPlugin.AddToggleListenerAsync"/> for toggle notifications; the remaining
/// callbacks keep their upstream defaults.
/// </remarks>
public sealed record InspectOptions
{
    /// <summary>Whether the inspect map is shown initially. Upstream default: <see langword="false"/>.</summary>
    [JsonPropertyName("showInspectMap")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? ShowInspectMap { get; init; }

    /// <summary>Whether the inspect toggle button is shown. Upstream default: <see langword="true"/>.</summary>
    [JsonPropertyName("showInspectButton")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? ShowInspectButton { get; init; }

    /// <summary>Whether feature popups are shown in inspect mode. Upstream default: <see langword="true"/>.</summary>
    [JsonPropertyName("showInspectMapPopup")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? ShowInspectMapPopup { get; init; }

    /// <summary>Whether feature popups are shown on the normal map. Upstream default: <see langword="true"/>.</summary>
    [JsonPropertyName("showMapPopup")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? ShowMapPopup { get; init; }

    /// <summary>Whether normal-map popups follow the pointer. Upstream default: <see langword="true"/>.</summary>
    [JsonPropertyName("showMapPopupOnHover")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? ShowMapPopupOnHover { get; init; }

    /// <summary>Whether inspect-map popups follow the pointer. Upstream default: <see langword="true"/>.</summary>
    [JsonPropertyName("showInspectMapPopupOnHover")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? ShowInspectMapPopupOnHover { get; init; }

    /// <summary>Whether a click toggles hover popups on and off. Upstream default: <see langword="false"/>.</summary>
    [JsonPropertyName("blockHoverPopupOnClick")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? BlockHoverPopupOnClick { get; init; }

    /// <summary>Background color of the inspect map.</summary>
    [JsonPropertyName("backgroundColor")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BackgroundColor { get; init; }

    /// <summary>Minimum click distance, in pixels, used to select features. Upstream default: <c>3</c>.</summary>
    [JsonPropertyName("selectThreshold")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? SelectThreshold { get; init; }

    /// <summary>Whether features are colored through the generated inspect style. Upstream default: <see langword="true"/>.</summary>
    [JsonPropertyName("useInspectStyle")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? UseInspectStyle { get; init; }

    /// <summary>
    /// Extra parameters passed to <c>queryRenderedFeatures</c>, for example
    /// <c>{ ["layers"] = new[] { "road_line" } }</c>.
    /// </summary>
    [JsonPropertyName("queryParameters")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, object?>? QueryParameters { get; init; }

    /// <summary>Additional sources to inspect, keyed by source id.</summary>
    [JsonPropertyName("sources")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, object?>? Sources { get; init; }

    /// <summary>Color theme of the control. Upstream default: <see cref="InspectTheme.system"/>.</summary>
    [JsonPropertyName("theme")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public InspectTheme? Theme { get; init; }

    /// <summary>Overrides for the light theme colors.</summary>
    [JsonPropertyName("lightColors")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public InspectThemeColors? LightColors { get; init; }

    /// <summary>Overrides for the dark theme colors.</summary>
    [JsonPropertyName("darkColors")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public InspectThemeColors? DarkColors { get; init; }
}

/// <summary>Color theme of the inspect control.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum InspectTheme
{
    /// <summary>Light theme.</summary>
    light,

    /// <summary>Dark theme.</summary>
    dark,

    /// <summary>Follow the operating system preference (upstream default).</summary>
    system,
}

/// <summary>Overrides for the inspect control theme colors.</summary>
public sealed record InspectThemeColors
{
    /// <summary>Popup text color.</summary>
    [JsonPropertyName("popupText")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PopupText { get; init; }

    /// <summary>Popup background color.</summary>
    [JsonPropertyName("popupBg")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PopupBackground { get; init; }

    /// <summary>Popup feature border color.</summary>
    [JsonPropertyName("popupBorder")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PopupBorder { get; init; }

    /// <summary>Toggle button icon fill color.</summary>
    [JsonPropertyName("buttonIcon")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ButtonIcon { get; init; }

    /// <summary>Control group background color.</summary>
    [JsonPropertyName("ctrlBg")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ControlBackground { get; init; }

    /// <summary>Inspect mode background color.</summary>
    [JsonPropertyName("inspectBackground")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? InspectBackground { get; init; }
}

/// <summary>Payload of <see cref="InspectPlugin.AddToggleListenerAsync"/>.</summary>
public sealed record InspectToggleEventArgs
{
    /// <summary>Whether the inspect map is now shown.</summary>
    [JsonPropertyName("showInspectMap")]
    public bool ShowInspectMap { get; init; }
}
