# DP.Blazor.MapLibre.DirectionsPlugin

**Directions** plugin for [DP.Blazor.MapLibre](https://github.com/DenisPolagaev/DP.Blazor.MapLibre), wrapping [@maplibre/maplibre-gl-directions](https://github.com/maplibre/maplibre-gl-directions).

Shows routes on the map and lets the user add, drag and remove waypoints. Any OSRM- or Mapbox Directions API-compatible routing provider works.

## Install

```bash
dotnet add package DP.Blazor.MapLibre.DirectionsPlugin
```

The core `DP.Blazor.MapLibre` package is referenced automatically.

## Quick start

```razor
@using DP.Blazor.MapLibre.DirectionsPlugin
@using DP.Blazor.MapLibre.Models

<MapLibre @ref="_map" Options="_options" OnLoad="OnMapLoad" />

@code {
    private MapLibre _map = new();
    private readonly DirectionsPlugin _directions = new();

    private static readonly DirectionsOptions Options = new()
    {
        // The public OSRM server is for demos only; point Api at your own provider.
        Api = "https://router.project-osrm.org/route/v1",
        Profile = "driving",
    };

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
            await _map.RegisterPlugin(_directions);
    }

    private async Task OnMapLoad(EventArgs _)
    {
        await _directions.AttachAsync(Options);
        await _directions.SetInteractiveAsync(true);
        await _directions.SetWaypointsAsync(
        [
            new LngLat(37.6173, 55.7558),
            new LngLat(37.6208, 55.7539),
        ]);
    }
}
```

## Documentation

- [Directions plugin guide](https://github.com/DenisPolagaev/DP.Blazor.MapLibre/blob/main/docs/content/plugins/directions-plugin.md)
- [Documentation site](https://denispolagaev.github.io/DP.Blazor.MapLibre/)

## License

Targets .NET 8, 9, 10 and 11. Released under the [Unlicense](https://github.com/DenisPolagaev/DP.Blazor.MapLibre/blob/main/UNLICENSE).

The package bundles `@maplibre/maplibre-gl-directions` 0.10.1. See [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
