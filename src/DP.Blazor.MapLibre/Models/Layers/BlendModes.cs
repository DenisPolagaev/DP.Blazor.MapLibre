namespace DP.Blazor.MapLibre.Models.Layers;

/// <summary>
/// Supported values for the <c>*-layer-blend</c> paint properties
/// (<see cref="FillLayerPaint.FillLayerBlend"/>, <see cref="LineLayerPaint.LineLayerBlend"/> and
/// <see cref="RasterLayerPaint.RasterLayerBlend"/>).
/// </summary>
/// <remarks>
/// MapLibre 6.18 introduced <c>normal</c>, <c>multiply</c>, <c>screen</c> and <c>overlay</c>;
/// 6.20 added the remaining <a href="https://www.w3.org/TR/compositing-1/">W3C compositing</a> modes.
/// The model keeps the properties as <see cref="string"/> so a stylesheet written against a newer
/// MapLibre build still serializes; these constants make the supported set discoverable and typo-proof.
/// </remarks>
public static class BlendModes
{
    /// <summary>Standard alpha compositing (default).</summary>
    public const string Normal = "normal";

    /// <summary>Multiplies the layer with the content underneath; darker results.</summary>
    public const string Multiply = "multiply";

    /// <summary>Inverse multiply; lighter results. Useful for glow and heat.</summary>
    public const string Screen = "screen";

    /// <summary>Multiplies or screens depending on the content underneath.</summary>
    public const string Overlay = "overlay";

    /// <summary>Keeps the darker of the two colors per channel.</summary>
    public const string Darken = "darken";

    /// <summary>Keeps the lighter of the two colors per channel.</summary>
    public const string Lighten = "lighten";

    /// <summary>Brightens the content underneath to reflect the layer color.</summary>
    public const string ColorDodge = "color-dodge";

    /// <summary>Darkens the content underneath to reflect the layer color.</summary>
    public const string ColorBurn = "color-burn";

    /// <summary>Multiplies or screens depending on the layer color, like a harsh spotlight.</summary>
    public const string HardLight = "hard-light";

    /// <summary>Darkens or lightens depending on the layer color, like a diffused spotlight.</summary>
    public const string SoftLight = "soft-light";

    /// <summary>Subtracts the darker color from the lighter one; identical colors give black.</summary>
    public const string Difference = "difference";

    /// <summary>Like <see cref="Difference"/> with lower contrast in the mid-tones.</summary>
    public const string Exclusion = "exclusion";

    /// <summary>Takes the hue of the layer and the saturation/luminosity of the content underneath.</summary>
    public const string Hue = "hue";

    /// <summary>Takes the saturation of the layer and the hue/luminosity of the content underneath.</summary>
    public const string Saturation = "saturation";

    /// <summary>Takes the hue/saturation of the layer and the luminosity of the content underneath.</summary>
    public const string Color = "color";

    /// <summary>Takes the luminosity of the layer and the hue/saturation of the content underneath.</summary>
    public const string Luminosity = "luminosity";

    /// <summary>Additive blending; the layer is added to the content underneath.</summary>
    public const string PlusLighter = "plus-lighter";

    /// <summary>Every value MapLibre GL JS 6.20+ accepts for <c>*-layer-blend</c>.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        Normal,
        Multiply,
        Screen,
        Overlay,
        Darken,
        Lighten,
        ColorDodge,
        ColorBurn,
        HardLight,
        SoftLight,
        Difference,
        Exclusion,
        Hue,
        Saturation,
        Color,
        Luminosity,
        PlusLighter,
    ];
}
