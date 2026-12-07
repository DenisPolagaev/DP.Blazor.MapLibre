using System.Text.Json;
using System.Text.Json.Nodes;
using DP.Blazor.MapLibre.Models.Layers;
using OneOf;
using Xunit;

namespace DP.Blazor.MapLibre.Tests;

/// <summary>
/// Contract tests for APIs added in MapLibre GL JS 6.20-6.21:
/// <c>fill-rounded-corner-distance</c>, the complete W3C <c>*-layer-blend</c> set and
/// <c>pitch</c>/<c>bearing</c> expressions in layer filters.
/// </summary>
public class MapLibre621ContractTests
{
    [Fact]
    public void FillLayer_RoundedCornerDistance_SerializesUnderPaint()
    {
        var layer = new FillLayer
        {
            Id = "bands",
            Source = "grid",
            Paint = new FillLayerPaint { FillRoundedCornerDistance = 12.5 },
        };

        var json = JsonSerializer.Serialize(layer).Replace(" ", string.Empty);

        Assert.Contains("\"paint\":{\"fill-rounded-corner-distance\":12.5}", json);
    }

    [Fact]
    public void FillLayer_RoundedCornerDistance_IsOmittedWhenUnset()
    {
        var layer = new FillLayer
        {
            Id = "bands",
            Source = "grid",
            Paint = new FillLayerPaint { FillOpacity = 0.5 },
        };

        var json = JsonSerializer.Serialize(layer);

        Assert.DoesNotContain("fill-rounded-corner-distance", json, StringComparison.Ordinal);
    }

    [Fact]
    public void FillLayer_RoundedCornerDistance_AcceptsZoomInterpolation()
    {
        // data-constant paint property: not data-driven and not transitionable, but interpolated on zoom.
        var expression = JsonNode.Parse("""["interpolate",["linear"],["zoom"],10,0,14,300]""")!.AsArray();
        var layer = new FillLayer
        {
            Id = "bands",
            Source = "grid",
            Paint = new FillLayerPaint
            {
                FillRoundedCornerDistance = OneOf<double, JsonArray>.FromT1(expression),
            },
        };

        var json = JsonSerializer.Serialize(layer).Replace(" ", string.Empty);

        Assert.Contains(
            "\"fill-rounded-corner-distance\":[\"interpolate\",[\"linear\"],[\"zoom\"],10,0,14,300]",
            json);
    }

    [Fact]
    public void Expr_PitchAndBearing_MatchTheStyleSpecShape()
    {
        Assert.Equal("zoom", Assert.Single(Expr.Zoom));
        Assert.Equal("pitch", Assert.Single(Expr.Pitch));
        Assert.Equal("bearing", Assert.Single(Expr.Bearing));
    }

    [Fact]
    public void BlendModes_CoverTheFullW3CSetOnce()
    {
        Assert.Equal(17, BlendModes.All.Count);
        Assert.Equal(BlendModes.All.Count, BlendModes.All.Distinct(StringComparer.Ordinal).Count());
        Assert.All(BlendModes.All, mode => Assert.Matches("^[a-z]+(-[a-z]+)*$", mode));

        var layer = new RasterLayer
        {
            Id = "hillshade",
            Source = "hillshade",
            Paint = new RasterLayerPaint { RasterLayerBlend = BlendModes.SoftLight },
        };

        Assert.Contains(
            "\"raster-layer-blend\":\"soft-light\"",
            JsonSerializer.Serialize(layer).Replace(" ", string.Empty));
    }
}
