# DP.Blazor.MapLibre.InspectPlugin

**Inspect** plugin for [DP.Blazor.MapLibre](https://github.com/DenisPolagaev/DP.Blazor.MapLibre), wrapping [maplibre-gl-inspect](https://github.com/geoql/maplibre-gl-inspect).

The control lists every feature of the vector sources on the map and shows their properties on hover. It also provides an inspect map that colors layers by source.

## Install

```bash
dotnet add package DP.Blazor.MapLibre.InspectPlugin
```

The core `DP.Blazor.MapLibre` package is referenced automatically.

## Quick start

```razor
@using DP.Blazor.MapLibre.InspectPlugin

<MapLibre @ref="_map" Options="_options" OnLoad="OnMapLoad" />

@code {
    private MapLibre _map = new();
    private readonly InspectPlugin _inspect = new();

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
            await _map.RegisterPlugin(_inspect);
    }

    private async Task OnMapLoad(EventArgs _) =>
        await _inspect.AddControlAsync(new InspectOptions
        {
            ShowInspectMap = true,
            Theme = InspectTheme.dark,
        });
}
```

The control stylesheet is loaded by the plugin during initialization; no manual `<link>` is required.

## Documentation

- [Inspect plugin guide](https://github.com/DenisPolagaev/DP.Blazor.MapLibre/blob/main/docs/content/plugins/inspect-plugin.md)
- [Documentation site](https://denispolagaev.github.io/DP.Blazor.MapLibre/)

## License

Targets .NET 8, 9, 10 and 11. Released under the [Unlicense](https://github.com/DenisPolagaev/DP.Blazor.MapLibre/blob/main/UNLICENSE).

The package bundles `maplibre-gl-inspect` 0.0.13 and inlines `randomcolor` 0.6.2. See [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
