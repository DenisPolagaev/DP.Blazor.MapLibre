# Night layer plugin

The **Night layer plugin** shades the part of the map where the sun is below the horizon. It computes the solar terminator and renders the night hemisphere as a standard MapLibre `GeoJSON` fill layer. There is **no external JavaScript dependency** and no large data archive.

The plugin project lives at `src/plugins/DP.Blazor.MapLibre.NightLayerPlugin`.

## Installation

```shell
dotnet add package DP.Blazor.MapLibre.NightLayerPlugin
```

## Register the plugin

Register the plugin in `OnAfterRenderAsync`, then attach it after the map is ready:

```csharp
@using DP.Blazor.MapLibre.NightLayerPlugin
@using DP.Blazor.MapLibre.Models.Style

<MapLibre @ref="_map" Options="_options" OnLoad="OnMapLoad" />

@code {
    private MapLibre _map = new();
    private readonly NightLayerPlugin _nightLayer = new();
    private bool _pendingAttach;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await _map.RegisterPlugin(_nightLayer);

            if (_pendingAttach)
            {
                await AttachAsync();
            }
        }
    }

    private async Task OnMapLoad(EventArgs _)
    {
        if (!_nightLayer.IsInitialized)
        {
            _pendingAttach = true;
            return;
        }

        await AttachAsync();
    }

    private async Task AttachAsync()
    {
        _pendingAttach = false;
        await _map.SetProjection(new ProjectionSpecification { Type = "globe" });
        await _nightLayer.AttachAsync(new NightLayerOptions
        {
            Color = "#0b1020",
            Opacity = 0.6,
        });
    }
}
```

The globe projection is optional; the overlay also works with the default Mercator projection.

## How it works

- The solar position is computed from UTC with a low-precision NOAA-style formula.
- The terminator is sampled every 2 degrees of longitude and closed over the dark pole.
- The overlay consists of a `nightlayer` GeoJSON source and a `nightlayer` fill layer.
- When `Date` is omitted, the polygon is refreshed every `UpdateInterval` milliseconds (default 60 seconds). A fixed date or `UpdateInterval = 0` keeps the scene static.

This is a visual day/night indicator, not a physically based atmosphere renderer. It creates no textures, shaders, web workers or extra downloads.

## API overview

| Member | Description |
| --- | --- |
| `IsActive` | Whether the overlay is attached. |
| `AttachAsync(options)` | Adds or replaces the overlay. Call after the style is loaded. |
| `RemoveAsync()` | Removes the fill layer and source but keeps the plugin initialized. |
| `SetDateAsync(date)` | Fixes the sun position; `null` follows the clock. |
| `GetDateAsync()` | Returns the fixed date, or `null` when following the clock. |
| `SetOpacityAsync(value)` | Sets fill opacity (0–1). |
| `GetOpacityAsync()` | Returns the fill opacity. |
| `SetColorAsync(color)` | Sets the fill color. |
| `SetUpdateIntervalAsync(ms)` | Sets the refresh interval; `0` freezes the overlay. |
| `GetUpdateIntervalAsync()` | Returns the refresh interval. |
| `RefreshAsync()` | Recomputes the terminator now. |
| `GetSubsolarPointAsync(date)` | Returns the subsolar point; works without attaching. |
| `DetachAsync()` / `DisposeAsync()` | Remove the overlay and release the JavaScript module. |

## Options

| Property | Default | Description |
| --- | --- | --- |
| `Date` | `null` | Fixed sun position; `null` follows the clock. |
| `Color` | `#000000` | Night fill color. |
| `Opacity` | `0.55` | Night fill opacity. |
| `UpdateInterval` | `60000` | Terminator refresh interval in milliseconds; `0` disables refresh. |
| `BeforeLayerId` | `null` | Insert the fill below this layer (for example below labels). |

## Live example

See the [Night layer example](./examples/night-layer.md).
