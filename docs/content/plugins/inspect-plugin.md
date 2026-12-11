# Inspect plugin

The **Inspect plugin** shows every feature of the vector sources on the map and displays feature properties on hover. It also provides an inspect map that colors layers by source. It wraps [maplibre-gl-inspect](https://github.com/geoql/maplibre-gl-inspect) for MapLibre GL JS.

The plugin project lives at `src/plugins/DP.Blazor.MapLibre.InspectPlugin`.

## Installation

```shell
dotnet add package DP.Blazor.MapLibre.InspectPlugin
```

## Stylesheet

No stylesheet link is needed. The plugin loads `style.css` from the package during initialization.

## Register the plugin

Register the plugin in `OnAfterRenderAsync`, then add the control after the map is ready:

```csharp
@using DP.Blazor.MapLibre.InspectPlugin

<MapLibre @ref="_map" Options="_options" OnLoad="OnMapLoad" />

@code {
    private MapLibre _map = new();
    private readonly InspectPlugin _inspect = new();
    private bool _pendingAdd;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await _map.RegisterPlugin(_inspect);

            if (_pendingAdd)
            {
                await AddControlAsync();
            }
        }
    }

    private async Task OnMapLoad(EventArgs _)
    {
        if (!_inspect.IsInitialized)
        {
            _pendingAdd = true;
            return;
        }

        await AddControlAsync();
    }

    private async Task AddControlAsync()
    {
        _pendingAdd = false;
        await _inspect.AddControlAsync(new InspectOptions
        {
            ShowInspectMap = true,
            Theme = InspectTheme.dark,
        });
    }
}
```

Inspect works with vector sources. Use a vector style (for example `MapStyle.OpenFreeMap.Liberty`) when you want features to inspect.

## API overview

| Member | Description |
| --- | --- |
| `AddControlAsync(options, position)` | Adds or replaces the control. Default position: top-right. |
| `RemoveControlAsync()` | Removes the control and releases toggle listeners. |
| `ToggleInspectorAsync()` | Shows or hides the inspect map. |
| `SetThemeAsync(theme)` | Switches the control theme at runtime. |
| `GetThemeAsync()` | Returns the active theme. |
| `RenderAsync()` | Rebuilds the inspect layers and popups from the current style. |
| `AddToggleListenerAsync(handler)` | Subscribes to the control's toggle callback. |
| `DetachAsync()` / `DisposeAsync()` | Remove the control and release the JavaScript module. |

## Options

`InspectOptions` mirrors the upstream options:

| Property | Description |
| --- | --- |
| `ShowInspectMap` | Show the inspect map initially. Upstream default: `false`. |
| `ShowInspectButton` | Show the inspect toggle button. Upstream default: `true`. |
| `ShowInspectMapPopup` | Show feature popups in inspect mode. Upstream default: `true`. |
| `ShowMapPopup` | Show feature popups on the normal map. Upstream default: `true`. |
| `ShowMapPopupOnHover` | Popups follow the pointer on the normal map. Upstream default: `true`. |
| `ShowInspectMapPopupOnHover` | Popups follow the pointer in inspect mode. Upstream default: `true`. |
| `BlockHoverPopupOnClick` | A click toggles hover popups on and off. Upstream default: `false`. |
| `BackgroundColor` | Background color of the inspect map. |
| `SelectThreshold` | Click distance used to select features. Upstream default: `3`. |
| `UseInspectStyle` | Color features through the generated inspect style. Upstream default: `true`. |
| `QueryParameters` | Extra `queryRenderedFeatures` parameters, for example `{ ["layers"] = new[] { "road_line" } }`. |
| `Sources` | Additional sources to inspect, keyed by source id. |
| `Theme` | `InspectTheme.light`, `dark` or `system` (default). |
| `LightColors` / `DarkColors` | `InspectThemeColors` overrides for each theme. |

The upstream function options `assignLayerColor`, `buildInspectStyle` and `renderPopup` are not serializable and keep their defaults. Use `AddToggleListenerAsync` instead of the upstream `toggleCallback`:

```csharp
private Listener? _toggleListener;

_toggleListener = await _inspect.AddToggleListenerAsync(args =>
    Console.WriteLine($"Inspect mode: {args.ShowInspectMap}"));
```

## Live example

See the [Inspect example](./examples/inspect.md).
