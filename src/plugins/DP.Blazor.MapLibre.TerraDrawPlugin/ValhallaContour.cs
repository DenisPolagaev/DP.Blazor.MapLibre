using System.Text.Json.Serialization;

namespace DP.Blazor.MapLibre.TerraDrawPlugin;

/// <summary>
/// One Valhalla isochrone contour. When passed to
/// <see cref="TerraDrawPlugin.SetIsochroneContoursAsync"/>, both <see cref="Time"/> and
/// <see cref="Distance"/> must be set because the upstream settings table renders an input for both.
/// </summary>
public sealed class ValhallaContour
{
    [JsonPropertyName("time")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Time { get; set; }

    [JsonPropertyName("distance")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Distance { get; set; }

    [JsonPropertyName("color")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Color { get; set; }
}
