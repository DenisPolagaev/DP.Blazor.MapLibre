using System.Text.Json.Serialization;

namespace DP.Blazor.MapLibre.ProjPlugin;

/// <summary>
/// One projected CRS bundled in PROJ's <c>proj.db</c>, as returned by <see cref="ProjPlugin.ListCrsAsync"/>.
/// </summary>
public sealed class ProjCrsInfo
{
    /// <summary>Authority-qualified code, for example <c>EPSG:5070</c> or <c>ESRI:54030</c>.</summary>
    [JsonPropertyName("code")]
    public string Code { get; set; } = string.Empty;

    /// <summary>Canonical (English) CRS name from <c>proj.db</c>.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Real-world area of use as <c>[west, south, east, north]</c> degrees, or <c>null</c> when <c>proj.db</c> has no
    /// valid bounding box for the CRS.
    /// </summary>
    [JsonPropertyName("bounds")]
    public double[]? Bounds { get; set; }
}
