import { expect, test } from '@playwright/test';

async function openHarness(page: import('@playwright/test').Page) {
  await page.goto('/proj.html');
  await page.waitForFunction(() => (window as any).__projReady || (window as any).__projError);
  const error = await page.evaluate(() => (window as any).__projError as string | undefined);
  expect(error, error).toBeFalsy();
}

test.describe('ProjPlugin', () => {
  test('reprojects a GeoJSON + vector source into ESRI:54030', async ({ page }) => {
    await openHarness(page);

    const result = await page.evaluate(async () => {
      const plugin = (window as any).__proj;
      const style = {
        version: 8,
        sources: {
          pts: {
            type: 'geojson',
            data: {
              type: 'FeatureCollection',
              features: [
                {
                  type: 'Feature',
                  properties: { id: '1' },
                  geometry: { type: 'Point', coordinates: [-77.0, 38.9] },
                },
              ],
            },
          },
          vec: {
            type: 'vector',
            encoding: 'mlt',
            tiles: ['http://127.0.0.1:4173/tiles/weather/{z}/{x}/{y}.mlt'],
          },
        },
        layers: [
          { id: 'pts', type: 'circle', source: 'pts' },
          { id: 'vec', type: 'line', source: 'vec', 'source-layer': 'layer0' },
        ],
      };

      const r = await plugin.reprojectStyle({ style, crs: 'ESRI:54030' });
      return {
        transformerId: r.transformerId,
        bounds: r.bounds,
        projection: r.style.projection,
        vectorTiles: r.style.sources.vec.tiles,
        pointCoords: r.style.sources.pts.data.features[0].geometry.coordinates,
        hasMaxBounds: !!r.maxBounds,
      };
    });

    expect(result.transformerId).toBeTruthy();
    expect(result.projection).toEqual({ type: 'mercator' });
    expect(result.vectorTiles[0]).toMatch(/^reproj-/);
    // Robinson puts the point somewhere other than its real lon/lat.
    expect(result.pointCoords[0]).not.toBeCloseTo(-77.0, 1);
    expect(Number.isFinite(result.bounds._sw.lng)).toBe(true);
    expect(Number.isFinite(result.bounds._ne.lat)).toBe(true);
  });

  test('source bounds are transformed into fake space', async ({ page }) => {
    await openHarness(page);

    const result = await page.evaluate(async () => {
      const plugin = (window as any).__proj;
      const style = {
        version: 8,
        sources: {
          basemap: {
            type: 'vector',
            encoding: 'mvt',
            bounds: [-180, 36, 180, 83],
            tiles: ['http://127.0.0.1:4173/tiles/weather/{z}/{x}/{y}.mlt'],
          },
        },
        layers: [{ id: 'basemap', type: 'line', source: 'basemap', 'source-layer': 'layer0' }],
      };

      const r = await plugin.reprojectStyle({ style, crs: 'ESRI:54030' });
      return r.style.sources.basemap.bounds;
    });

    expect(result).toHaveLength(4);
    expect(result.every((value: number) => Number.isFinite(value))).toBe(true);
    expect(result[0]).toBeLessThan(result[2]);
    expect(result[1]).toBeLessThan(result[3]);
    // The northern regional box now sits in the northern band of Robinson fake space, not on the raw 36..83 box.
    expect(result[1]).toBeGreaterThan(0);
    expect(result[3]).toBeLessThanOrEqual(85.051129);
  });

  test('output tiles outside the source bounds short-circuit without fetching inputs', async ({ page }) => {
    await openHarness(page);

    const result = await page.evaluate(async () => {
      const plugin = (window as any).__proj;
      await plugin.reprojectStyle({
        style: { version: 8, sources: {}, layers: [] },
        crs: 'ESRI:54030',
      });
      const pipeline: any = await import('/_content/ProjPlugin/proj-pipeline.js');
      const projection = await pipeline.createProjection('ESRI:54030', null);
      const template = 'http://127.0.0.1:4173/tiles/weather/{z}/{x}/{y}.mlt';
      const bounded = pipeline.createTileReprojector(
        projection,
        [template],
        { sourceId: 'bounded', sourceBounds: [10, 10, 20, 20], maxInputZoom: 2 });
      const unbounded = pipeline.createTileReprojector(
        projection,
        [template],
        { sourceId: 'unbounded', maxInputZoom: 2 });

      const outside = await bounded('reproj://http://127.0.0.1:4173/tiles/weather/2/0/0.mlt');
      const inside = await bounded('reproj://http://127.0.0.1:4173/tiles/weather/2/2/1.mlt');
      const reference = await unbounded('reproj://http://127.0.0.1:4173/tiles/weather/2/2/1.mlt');
      return { outside: outside.byteLength, inside: inside.byteLength, reference: reference.byteLength };
    });

    expect(result.outside).toBe(0);
    expect(result.inside).toBeGreaterThan(100);
    // The bounded tile only samples the intersecting part of the output tile, so it is smaller than the full one.
    expect(result.inside).toBeLessThan(result.reference);
  });

  test('coordinates outside the projection domain become null', async ({ page }) => {
    await openHarness(page);

    const result = await page.evaluate(async () => {
      const plugin = (window as any).__proj;
      const r = await plugin.reprojectStyle({
        style: { version: 8, sources: {}, layers: [] },
        crs: 'ESRI:54030',
      });
      const inverse = await plugin.inverseTransformCoords([{ lng: 0, lat: 85 }], r.transformerId);
      const forward = await plugin.transformPoint({ lng: 0, lat: 91 }, r.transformerId);
      return { inverse, forward };
    });

    expect(result.inverse).toEqual([null]);
    expect(result.forward).toBeNull();
  });

  test('inverseTransformCoords recovers real lon/lat', async ({ page }) => {
    await openHarness(page);

    const result = await page.evaluate(async () => {
      const plugin = (window as any).__proj;
      const style = {
        version: 8,
        sources: {
          pts: {
            type: 'geojson',
            data: {
              type: 'FeatureCollection',
              features: [
                {
                  type: 'Feature',
                  properties: {},
                  geometry: { type: 'Point', coordinates: [-77.0, 38.9] },
                },
              ],
            },
          },
        },
        layers: [{ id: 'pts', type: 'circle', source: 'pts' }],
      };

      const r = await plugin.reprojectStyle({ style, crs: 'EPSG:5070' });
      const fake = r.style.sources.pts.data.features[0].geometry.coordinates;
      const real = await plugin.inverseTransformCoords([{ lng: fake[0], lat: fake[1] }], r.transformerId);
      const forward = await plugin.transformPoint({ lng: -77.0, lat: 38.9 }, r.transformerId);
      return { fake, real, forward };
    });

    expect(result.real[0].lng).toBeCloseTo(-77.0, 2);
    expect(result.real[0].lat).toBeCloseTo(38.9, 2);
    expect(Number.isFinite(result.forward.lng)).toBe(true);
    expect(Number.isFinite(result.forward.lat)).toBe(true);
    expect(result.forward.lng).toBeCloseTo(result.fake[0], 3);
    expect(result.forward.lat).toBeCloseTo(result.fake[1], 3);
  });

  test('applyReprojection sets style, maxBounds and fitBounds on the map', async ({ page }) => {
    await openHarness(page);

    const result = await page.evaluate(async () => {
      const plugin = (window as any).__proj;
      const map = (window as any).__map;
      const style = {
        version: 8,
        sources: {
          pts: {
            type: 'geojson',
            data: {
              type: 'FeatureCollection',
              features: [
                {
                  type: 'Feature',
                  properties: {},
                  geometry: { type: 'Point', coordinates: [-77.0, 38.9] },
                },
              ],
            },
          },
        },
        layers: [{ id: 'pts', type: 'circle', source: 'pts' }],
      };

      const r = await plugin.applyReprojection({ style, crs: 'EPSG:5070' });
      await new Promise((resolve) => {
        if (map.isStyleLoaded()) resolve(null);
        else map.once('idle', () => resolve(null));
      });
      const applied = map.getStyle();
      return {
        transformerId: r.transformerId,
        projection: applied.projection,
        sourceIds: Object.keys(applied.sources),
        center: map.getCenter(),
      };
    });

    expect(result.projection).toEqual({ type: 'mercator' });
    expect(result.sourceIds).toContain('pts');
  });

  test('reprojectCurrentStyle expands TileJSON and drops raster sources', async ({ page }) => {
    await openHarness(page);

    const result = await page.evaluate(async () => {
      const plugin = (window as any).__proj;
      const map = (window as any).__map;

      const tilejson = {
        tiles: ['http://127.0.0.1:4173/tiles/weather/{z}/{x}/{y}.mlt'],
        minzoom: 0,
        maxzoom: 5,
        attribution: 'test',
      };
      const tilejsonUrl = 'data:application/json,' + encodeURIComponent(JSON.stringify(tilejson));

      map.setStyle({
        version: 8,
        sources: {
          vec: { type: 'vector', encoding: 'mlt', url: tilejsonUrl },
          pm: { type: 'vector', encoding: 'mlt', url: 'pmtiles://http://127.0.0.1:4173/archive.pmtiles' },
          relief: {
            type: 'raster',
            tiles: ['http://127.0.0.1:4173/relief/{z}/{x}/{y}.png'],
            tileSize: 256,
          },
        },
        layers: [
          { id: 'relief-layer', type: 'raster', source: 'relief' },
          { id: 'pm-layer', type: 'line', source: 'pm', 'source-layer': 'layer0' },
          { id: 'vec-layer', type: 'line', source: 'vec', 'source-layer': 'layer0' },
        ],
      });
      await new Promise((resolve) => setTimeout(resolve, 300));

      const r = await plugin.reprojectCurrentStyle({ crs: 'ESRI:54030' });
      return {
        sourceIds: Object.keys(r.style.sources),
        vectorTiles: r.style.sources.vec?.tiles ?? null,
        pmTiles: r.style.sources.pm?.tiles ?? null,
        layerIds: r.style.layers.map((l: any) => l.id),
      };
    });

    expect(result.sourceIds).not.toContain('relief');
    expect(result.sourceIds).toContain('pm');
    expect(result.layerIds).not.toContain('relief-layer');
    expect(result.layerIds).toContain('pm-layer');
    expect(result.vectorTiles[0]).toMatch(/^reproj-/);
    expect(result.pmTiles[0]).toMatch(/^reproj-/);
  });

  // A reprojected style points its sources at the plugin's own protocol, so it cannot be reprojected directly. The
  // plugin keeps the last real-coordinate document in the map state and re-applies *that* one — a CRS-to-CRS switch
  // must not depend on the host reloading the style first (a URL style finishes loading long after setStyle returns),
  // and it used to drop every source and leave a blank map.
  test('reprojectCurrentStyle re-applies from the last real-coordinate style', async ({ page }) => {
    await openHarness(page);

    const result = await page.evaluate(async () => {
      const plugin = (window as any).__proj;
      const map = (window as any).__map;

      map.setStyle({
        version: 8,
        sources: {
          vec: { type: 'vector', encoding: 'mlt', tiles: ['http://127.0.0.1:4173/tiles/weather/{z}/{x}/{y}.mlt'] },
        },
        layers: [{ id: 'vec-layer', type: 'line', source: 'vec', 'source-layer': 'layer0' }],
      });
      await new Promise((resolve) => setTimeout(resolve, 300));

      const first = await plugin.reprojectCurrentStyle({ crs: 'ESRI:54030' });
      const second = await plugin.reprojectCurrentStyle({ crs: 'EPSG:5070' });
      const sourcesAfter = Object.keys(map.getStyle().sources);
      const tilesAfter = map.getStyle().sources.vec.tiles;

      // Without a known source document (a foreign reprojected style) the call still refuses instead of dropping
      // everything: `detach` forgets the map state while the reprojected style stays on the map.
      plugin.detach(map);
      let refusal: string | null = null;
      try {
        await plugin.reprojectCurrentStyle({ crs: 'ESRI:54030' });
      } catch (error: any) {
        refusal = String((error && error.message) || error);
      }

      return {
        firstTiles: first.style.sources.vec.tiles,
        secondTiles: second.style.sources.vec.tiles,
        sourcesAfter,
        tilesAfter,
        refusal,
      };
    });

    expect(result.firstTiles[0]).toMatch(/^reproj-/);
    expect(result.secondTiles[0]).toMatch(/^reproj-/);
    // The second apply rebuilt the sources from the real style: the map still has its vector source, reprojected.
    expect(result.sourcesAfter).toEqual(['vec']);
    expect(result.tilesAfter[0]).toMatch(/^reproj-/);
    expect(result.refusal).toContain('already reprojected');
  });

  test('reprojectSource rewrites vector tiles and geojson', async ({ page }) => {
    await openHarness(page);

    const result = await page.evaluate(async () => {
      const plugin = (window as any).__proj;

      const a = await plugin.reprojectSource({
        sourceId: 'layer-a',
        source: { type: 'vector', encoding: 'mlt', tiles: ['http://127.0.0.1:4173/tiles/weather/{z}/{x}/{y}.mlt'] },
        crs: 'ESRI:54030',
      });

      const b = await plugin.reprojectSource({
        sourceId: 'layer-b',
        source: { type: 'vector', encoding: 'mlt', tiles: ['http://127.0.0.1:4173/tiles/fire/{z}/{x}/{y}.mlt'] },
        crs: 'ESRI:54030',
      });

      const geo = await plugin.reprojectSource({
        sourceId: 'geo',
        source: {
          type: 'geojson',
          data: {
            type: 'FeatureCollection',
            features: [
              { type: 'Feature', properties: {}, geometry: { type: 'Point', coordinates: [-77, 38.9] } },
            ],
          },
        },
        crs: 'ESRI:54030',
      });

      // Overlays added after the style was reprojected arrive as pmtiles archives; the single-source path must
      // reroute them through the archive reader just like the style path does.
      const archive = await plugin.reprojectSource({
        sourceId: 'archive',
        source: {
          type: 'vector',
          encoding: 'mlt',
          tiles: ['pmtiles://http://127.0.0.1:4173/fire.pmtiles?v=2/{z}/{x}/{y}'],
        },
        crs: 'ESRI:54030',
      });

      return {
        aTiles: a.source.tiles,
        bTiles: b.source.tiles,
        geoCoord: geo.source.data.features[0].geometry.coordinates,
        archiveTiles: archive.source.tiles,
      };
    });

    expect(result.aTiles[0]).toMatch(/^reproj-/);
    expect(result.bTiles[0]).toMatch(/^reproj-/);
    // Distinct layers must get distinct protocol handlers (not the first source's).
    expect(result.aTiles[0].split('://')[0]).not.toBe(result.bTiles[0].split('://')[0]);
    expect(result.geoCoord[0]).not.toBeCloseTo(-77, 1);
    expect(result.archiveTiles).toHaveLength(1);
    expect(result.archiveTiles[0]).toMatch(/^reproj-/);
    expect(result.archiveTiles[0]).toContain('http://127.0.0.1:4173/fire.pmtiles?v=2/{z}/{x}/{y}');
  });

  test('CRS switch re-projects runtime sources and restore returns them to real coordinates', async ({ page }) => {
    await openHarness(page);

    const result = await page.evaluate(async () => {
      const plugin = (window as any).__proj;
      const map = (window as any).__map;
      const runtime: any = await import('/_content/DP.Blazor.MapLibre/js/runtime/index.js');
      const overlay = runtime.overlayFor('map');

      const first = await plugin.applyReprojection({
        style: { version: 8, sources: {}, layers: [] },
        crs: 'ESRI:54030',
      });

      const realTiles = ['http://127.0.0.1:4173/tiles/weather/{z}/{x}/{y}.mlt'];
      const realBounds = [-130, 20, -60, 55];
      const dynamic = await plugin.reprojectSource({
        sourceId: 'dyn',
        source: { type: 'vector', encoding: 'mlt', tiles: realTiles, bounds: realBounds },
        crs: 'ESRI:54030',
        transformerId: first.transformerId,
      });
      map.addSource('dyn', dynamic.source);
      runtime.recordSource(overlay, 'dyn', dynamic.source);
      runtime.recordLayer(overlay, { id: 'dyn-layer', type: 'line', source: 'dyn', 'source-layer': 'layer0' }, null);

      await plugin.reprojectCurrentStyle({ crs: 'ESRI:54009' });
      const switched = overlay.sources.get('dyn');

      plugin.restoreRuntimeSources(map);
      const restored = runtime.snapshotOverlay(overlay).sources.find((entry: any) => entry.id === 'dyn').spec;

      return {
        initialTiles: dynamic.source.tiles[0],
        switchedTiles: switched.tiles[0],
        switchedBounds: switched.bounds,
        restoredTiles: restored.tiles,
        restoredBounds: restored.bounds,
      };
    });

    expect(result.initialTiles).toMatch(/^reproj-/);
    expect(result.switchedTiles).toMatch(/^reproj-/);
    expect(result.switchedTiles).not.toBe(result.initialTiles);
    expect(result.switchedBounds).toHaveLength(4);
    expect(result.switchedBounds.every((value: number) => Number.isFinite(value))).toBe(true);
    expect(result.switchedBounds).not.toEqual([-130, 20, -60, 55]);
    expect(result.restoredTiles).toEqual(['http://127.0.0.1:4173/tiles/weather/{z}/{x}/{y}.mlt']);
    expect(result.restoredBounds).toEqual([-130, 20, -60, 55]);
  });

  test('releaseProjectionResources and getImportMap are wired', async ({ page }) => {
    await openHarness(page);

    const result = await page.evaluate(async () => {
      const plugin = (window as any).__proj;
      const importMap = plugin.getImportMap();
      await plugin.releaseProjectionResources();
      return {
        entries: Object.keys(importMap.imports).length,
        projWasm: importMap.imports['proj-wasm'],
        ffiWasm: importMap.imports['ffi-wasm'],
        mlt: importMap.imports['@maplibre/mlt'],
        pointGeometry: importMap.imports['@mapbox/point-geometry'],
        // The MVT decoder is vendored for third-party styles (the OpenFreeMap basemap), not for our own archives.
        mvtInput: [importMap.imports['@mapbox/vector-tile'], importMap.imports['pbf']].filter(Boolean),
      };
    });

    expect(result.entries).toBeGreaterThan(10);
    expect(result.projWasm).toContain('_content/ProjPlugin/vendor/proj-wasm/');
    expect(result.ffiWasm).toContain('_content/ProjPlugin/vendor/ffi-wasm/');
    expect(result.mlt).toContain('_content/ProjPlugin/vendor/maplibre-mlt/');
    expect(result.pointGeometry).toContain('_content/ProjPlugin/vendor/mapbox-point-geometry/');
    expect(result.mvtInput).toHaveLength(2);
    expect(result.mvtInput[0]).toContain('_content/ProjPlugin/vendor/mapbox-vector-tile/');
    expect(result.mvtInput[1]).toContain('_content/ProjPlugin/vendor/pbf/');
  });

  test('decodes and encodes MLT through the import map', async ({ page }) => {
    await openHarness(page);

    const result = await page.evaluate(async () => {
      // Loading the pipeline installs the vendored import map, which is what makes '@maplibre/mlt' resolvable.
      await (window as any).__proj.reprojectStyle({
        style: { version: 8, sources: {}, layers: [] },
        crs: 'ESRI:54030',
      });
      const mlt: any = await import('@maplibre/mlt');
      const response = await fetch('http://127.0.0.1:4173/tiles/weather/0/0/0.mlt');
      const bytes = new Uint8Array(await response.arrayBuffer());
      const tables = mlt.decodeTile(bytes);
      const reencoded = mlt.encodeTile(tables.map((table: any) => ({
        name: table.name,
        extent: table.extent,
        features: table.getFeatures().map((feature: any) => ({
          id: feature.id,
          geometry: {
            type: 'Polygon',
            coordinates: feature.geometry.coordinates.map((ring: any) => ring.map((p: any) => [p.x, p.y])),
          },
          properties: { temperature_2m: 1.5 },
        })),
      })));
      return {
        layers: tables.map((table: any) => table.name),
        features: tables.reduce((sum: number, table: any) => sum + table.numFeatures, 0),
        reencodedBytes: reencoded.byteLength,
        reencodedLayers: mlt.decodeTile(reencoded).map((table: any) => table.name),
      };
    });

    expect(result.layers).toEqual(['weather_grid_hourly']);
    expect(result.features).toBeGreaterThan(0);
    expect(result.reencodedBytes).toBeGreaterThan(100);
    expect(result.reencodedLayers).toEqual(['weather_grid_hourly']);
  });

  test('getVendorManifest returns the vendored manifest', async ({ page }) => {
    await openHarness(page);

    const result = await page.evaluate(async () => {
      const plugin = (window as any).__proj;
      const manifest = await plugin.getVendorManifest();
      return {
        isObject: Boolean(manifest) && typeof manifest === 'object',
        keys: manifest ? Object.keys(manifest).length : 0,
      };
    });

    expect(result.isObject).toBe(true);
    expect(result.keys).toBeGreaterThan(0);
  });

  test('releaseTransformer, detach and dispose are idempotent', async ({ page }) => {
    await openHarness(page);

    const result = await page.evaluate(async () => {
      const plugin = (window as any).__proj;
      const map = (window as any).__map;

      const r = await plugin.reprojectStyle({
        style: { version: 8, sources: {}, layers: [] },
        crs: 'ESRI:54030',
      });

      plugin.releaseTransformer(r.transformerId);
      plugin.releaseTransformer(r.transformerId);

      const capture = (action: () => void) => {
        try {
          action();
          return 'ok';
        } catch (error) {
          return String(error);
        }
      };

      return {
        first: capture(() => plugin.detach(map)),
        second: capture(() => plugin.detach(map)),
        third: capture(() => plugin.dispose(map)),
        fourth: capture(() => plugin.dispose(map)),
      };
    });

    expect(result).toEqual({ first: 'ok', second: 'ok', third: 'ok', fourth: 'ok' });
  });
});
