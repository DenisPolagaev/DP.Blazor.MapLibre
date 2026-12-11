# DP.Blazor.MapLibre.NightLayerPlugin

**Night-side overlay** plugin for [DP.Blazor.MapLibre](https://github.com/DenisPolagaev/DP.Blazor.MapLibre).

The plugin shades the part of the map where the sun is below the horizon. It computes the solar terminator and renders the night hemisphere as a standard MapLibre `GeoJSON` fill layer, so it has **no external JavaScript dependency** and adds only a few kilobytes to the app.

## Install

```bash
dotnet add package DP.Blazor.MapLibre.NightLayerPlugin
```

The core `DP.Blazor.MapLibre` package is referenced automatically.

## Quick start

```razor
@using DP.Blazor.MapLibre.NightLayerPlugin

<MapLibre @ref="_map" Options="_options" OnLoad="OnMapLoad" />

@code {
    private MapLibre _map = new();
    private readonly NightLayerPlugin _night = new();

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
            await _map.RegisterPlugin(_night);
    }

    private async Task OnMapLoad(EventArgs _) =>
        await _night.AttachAsync(new NightLayerOptions
        {
            Color = "#0b1020",
            Opacity = 0.6,
        });
}
```

## How it works

- The solar position is computed from the current UTC time with a low-precision NOAA-style formula.
- The terminator is sampled every 2 degrees of longitude and closed over the dark pole.
- The result is a `nightlayer` GeoJSON source and a `nightlayer` fill layer owned by the plugin.
- When `Date` is omitted, the polygon is refreshed every `UpdateInterval` milliseconds (default 60 seconds). A fixed `Date` or `UpdateInterval = 0` keeps the scene static.

This is a visual day/night indicator, not a physically based atmosphere renderer. It needs no LUT archive, no shaders and no extra downloads.

## API

| Member | Description |
| --- | --- |
| `AttachAsync(options)` | Adds or replaces the overlay. Call after the style is loaded. |
| `RemoveAsync()` | Removes the fill layer and source. |
| `SetDateAsync(date)` | Fixes the sun position; `null` follows the clock. |
| `GetDateAsync()` | Returns the fixed date, or `null` when following the clock. |
| `SetOpacityAsync(value)` | Sets fill opacity (0–1). |
| `SetColorAsync(color)` | Sets the fill color. |
| `SetUpdateIntervalAsync(ms)` | Sets the refresh interval; `0` freezes the overlay. |
| `RefreshAsync()` | Recomputes the terminator now. |
| `GetSubsolarPointAsync(date)` | Returns the subsolar point; works without attaching. |
| `DetachAsync()` / `DisposeAsync()` | Removes the overlay and releases the JavaScript module. |

## Options

| Property | Default | Description |
| --- | --- | --- |
| `Date` | `null` | Fixed sun position; `null` follows the clock. |
| `Color` | `#000000` | Night fill color. |
| `Opacity` | `0.55` | Night fill opacity. |
| `UpdateInterval` | `60000` | Terminator refresh interval in ms; `0` disables refresh. |
| `BeforeLayerId` | `null` | Insert the fill below this layer (for example below labels). |

## Documentation

- [Night layer plugin guide](https://github.com/DenisPolagaev/DP.Blazor.MapLibre/blob/main/docs/content/plugins/night-layer-plugin.md)
- [Documentation site](https://denispolagaev.github.io/DP.Blazor.MapLibre/)

## License

Targets .NET 8, 9, 10 and 11. Released under the [Unlicense](https://github.com/DenisPolagaev/DP.Blazor.MapLibre/blob/main/UNLICENSE).
