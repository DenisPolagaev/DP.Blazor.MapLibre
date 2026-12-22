import { expect, test } from '@playwright/test';

// The OpenFreeMap basemap the Map API serves is MVT and has no MLT build, so the projection pipeline has to read
// MVT as an input — and still answer with MLT, because that is what MapLibre decodes from the protocol handler.
// Our own archives stay MLT; this is the only MVT path in the plugin and it is an input decoder, not an encoder.
test('reprojects an MVT tile and answers with MLT', async ({ page }) => {
  await page.goto('/proj.html');
  await page.waitForFunction(() => (window as any).__projReady || (window as any).__projError);
  expect(await page.evaluate(() => (window as any).__projError ?? null)).toBeFalsy();

  const result = await page.evaluate(async () => {
    const plugin = (window as any).__proj;
    await plugin.reprojectStyle({ style: { version: 8, sources: {}, layers: [] }, crs: 'ESRI:54030' });
    const Pbf = (await import('pbf')).default;
    const pipeline: any = await import('/_content/ProjPlugin/proj-pipeline.js');
    const mlt: any = await import('@maplibre/mlt');

    // Minimal MVT writer: one layer with one polygon (a 512-unit square) and two properties.
    const zigzag = (value: number) => (value << 1) ^ (value >> 31);
    const pbf = new Pbf();
    pbf.writeMessage(3, (_layer: any, layer: any) => {
      layer.writeVarintField(15, 2); // version
      layer.writeStringField(1, 'basemap');

      layer.writeMessage(2, (_feature: any, feature: any) => {
        feature.writeVarintField(1, 7); // id
        feature.writePackedVarint(2, [0, 0, 1, 1]); // class -> "water", rank -> 3
        feature.writeVarintField(3, 3); // polygon
        feature.writePackedVarint(4, [
          (1 & 0x7) | (1 << 3), zigzag(0), zigzag(0), // MoveTo (0, 0)
          (2 & 0x7) | (3 << 3), zigzag(512), zigzag(0), zigzag(0), zigzag(512), zigzag(-512), zigzag(0), // LineTo
          (7 & 0x7) | (1 << 3), // ClosePath
        ]);
      });

      layer.writeStringField(3, 'class');
      layer.writeStringField(3, 'rank');
      layer.writeMessage(4, (_value: any, value: any) => value.writeStringField(1, 'water'));
      layer.writeMessage(4, (_value: any, value: any) => value.writeVarintField(5, 3));
      layer.writeVarintField(5, 4096); // extent
    });

    const bytes: Uint8Array = pbf.finish();
    const tileUrl = `data:application/octet-stream;base64,${btoa(String.fromCharCode(...bytes))}`;

    const projection = await pipeline.createProjection('ESRI:54030', null);
    const reprojectTile = pipeline.createTileReprojector(projection, [tileUrl], {
      sourceId: 'basemap',
      encoding: 'mvt',
    });
    const output: Uint8Array = await reprojectTile('reproj://basemap/0/0/0.mlt');
    const tables = mlt.decodeTile(output);
    const features = tables[0]?.getFeatures() ?? [];
    const inTile = (p: any) => Number.isFinite(p.x) && Number.isFinite(p.y)
      && p.x >= -64 && p.x <= 4096 + 64 && p.y >= -64 && p.y <= 4096 + 64;

    return {
      bytes: output.byteLength,
      layers: tables.map((table: any) => table.name),
      count: features.length,
      id: features[0]?.id ?? null,
      types: [...new Set(features.map((feature: any) => feature.geometry.type))],
      className: features[0]?.properties.class ?? null,
      rank: features[0]?.properties.rank ?? null,
      finite: features.every((feature: any) =>
        feature.geometry.coordinates.every((ring: any) => ring.every(inTile))),
    };
  });

  // 2 = Polygon / 5 = MultiPolygon: the MVT polygon stays a polygon after the round-trip.
  expect(result.bytes).toBeGreaterThan(50);
  expect(result.layers).toEqual(['basemap']);
  expect(result.count).toBeGreaterThan(0);
  expect(result.id).toBe(7);
  expect(result.types.every((type: number) => type === 2 || type === 5)).toBe(true);
  expect(result.className).toBe('water');
  expect(result.rank).toBe(3);
  expect(result.finite).toBe(true);
});

test('reprojected polygons keep a clean boundary when a source tile has an edge needle', async ({ page }) => {
  await page.goto('/proj.html');
  await page.waitForFunction(() => (window as any).__projReady || (window as any).__projError);
  expect(await page.evaluate(() => (window as any).__projError ?? null)).toBeFalsy();

  const result = await page.evaluate(async () => {
    const plugin = (window as any).__proj;
    await plugin.reprojectStyle({ style: { version: 8, sources: {}, layers: [] }, crs: 'ESRI:54030' });
    const Pbf = (await import('pbf')).default;
    const pipeline: any = await import('/_content/ProjPlugin/proj-pipeline.js');
    const mlt: any = await import('@maplibre/mlt');

    // OpenMapTiles ocean tiles carry a sub-pixel needle along the antimeridian edge (points near x=0).
    // Clipping that ring to the source square used to leave a zero-width spike, and the closing edge was
    // not densified, so Robinson output had a self-intersecting ring and a straight chunk of globe boundary.
    const zigzag = (value: number) => (value << 1) ^ (value >> 31);
    const ring = [[-64, -64], [4160, -64], [4160, 4160], [1, 4012], [0, 382], [0, 4010], [-64, 3919]];
    const geometry = [(1 & 0x7) | (1 << 3), zigzag(ring[0][0]), zigzag(ring[0][1])];
    geometry.push((2 & 0x7) | ((ring.length - 1) << 3));
    for (let i = 1; i < ring.length; i++) {
      geometry.push(zigzag(ring[i][0] - ring[i - 1][0]), zigzag(ring[i][1] - ring[i - 1][1]));
    }
    geometry.push((7 & 0x7) | (1 << 3));

    const pbf = new Pbf();
    pbf.writeMessage(3, (_layer: any, layer: any) => {
      layer.writeVarintField(15, 2);
      layer.writeStringField(1, 'water');
      layer.writeMessage(2, (_feature: any, feature: any) => {
        feature.writeVarintField(1, 308300);
        feature.writePackedVarint(2, [0, 0]);
        feature.writeVarintField(3, 3);
        feature.writePackedVarint(4, geometry);
      });
      layer.writeStringField(3, 'class');
      layer.writeMessage(4, (_value: any, value: any) => value.writeStringField(1, 'ocean'));
      layer.writeVarintField(5, 4096);
    });
    const bytes: Uint8Array = pbf.finish();
    const tileUrl = `data:application/octet-stream;base64,${btoa(String.fromCharCode(...bytes))}`;

    const projection = await pipeline.createProjection('ESRI:54030', null);
    const reprojectTile = pipeline.createTileReprojector(projection, [tileUrl], {
      sourceId: 'openmaptiles',
      encoding: 'mvt',
    });
    const output: Uint8Array = await reprojectTile('reproj://openmaptiles/1/0/1.mlt');
    const tables = mlt.decodeTile(output);
    const water = tables.find((table: any) => table.name === 'water');
    const feature = water?.getFeatures()[0];
    const rings: any[][] = [];
    const walk = (node: any) => {
      if (!Array.isArray(node)) return;
      if (node.length > 0 && node[0] && typeof node[0] === 'object' && !Array.isArray(node[0])) {
        rings.push(node);
        return;
      }
      node.forEach(walk);
    };
    walk(feature?.geometry?.coordinates);

    const crosses = (a: any, b: any, c: any, d: any) => {
      const ccw = (p: any, q: any, r: any) => (r.y - p.y) * (q.x - p.x) > (q.y - p.y) * (r.x - p.x);
      return ccw(a, c, d) !== ccw(b, c, d) && ccw(a, b, c) !== ccw(a, b, d);
    };
    let selfIntersections = 0;
    const outer = rings[0] ?? [];
    for (let i = 0; i < outer.length - 1; i++) {
      for (let j = i + 2; j < outer.length - 1; j++) {
        if (i === 0 && j === outer.length - 2) continue;
        if (crosses(outer[i], outer[i + 1], outer[j], outer[j + 1])) selfIntersections++;
      }
    }

    const fake = (await projection.toFake([[-180, -45]]))[0];
    const latToTileY = (lat: number, z: number) => {
      const m = Math.log(Math.tan(Math.PI / 4 + Math.max(-85.051128, Math.min(85.051128, lat)) * Math.PI / 360));
      return (1 - m / Math.PI) / 2 * Math.pow(2, z);
    };
    const expected = [
      ((fake[0] + 180) / 360 * 2 - 0) * 4096,
      (latToTileY(fake[1], 1) - 1) * 4096,
    ];
    const nearestBoundaryVertex = Math.min(...outer.map((p) => Math.hypot(p.x - expected[0], p.y - expected[1])));

    return {
      ringCount: rings.length,
      outerPoints: outer.length,
      selfIntersections,
      nearestBoundaryVertex,
      expected,
    };
  });

  expect(result.ringCount).toBeGreaterThan(0);
  expect(result.selfIntersections).toBe(0);
  // The antimeridian side is densified through the projection, so the ring follows the curved boundary
  // (without it the closing edge was one chord and the midpoint at latitude -45° sat hundreds of units away).
  expect(result.nearestBoundaryVertex).toBeLessThan(100);
});

test('regional CRS samples higher input zoom than a world CRS for the same output tile', async ({ page }) => {
  await page.goto('/proj.html');
  await page.waitForFunction(() => (window as any).__projReady || (window as any).__projError);
  expect(await page.evaluate(() => (window as any).__projError ?? null)).toBeFalsy();

  const result = await page.evaluate(async () => {
    const plugin = (window as any).__proj;
    await plugin.reprojectStyle({ style: { version: 8, sources: {}, layers: [] }, crs: 'ESRI:54030' });
    const pipeline: any = await import('/_content/ProjPlugin/proj-pipeline.js');
    const originalFetch = globalThis.fetch.bind(globalThis);
    const fixture = await originalFetch('/tiles/weather/2/0/0.mlt').then((response) => response.arrayBuffer());
    const template = 'http://127.0.0.1:4173/tiles/weather/{z}/{x}/{y}.mlt';

    async function requestedZooms(crs: string, area: number[] | null) {
      const requests: string[] = [];
      globalThis.fetch = async (input: any, init?: any) => {
        const url = String(input);
        if (url.includes('/tiles/weather/')) {
          requests.push(url);
          return new Response(fixture, { status: 200, headers: { 'Content-Type': 'application/octet-stream' } });
        }
        return originalFetch(input, init);
      };
      try {
        const projection = await pipeline.createProjection(crs, area);
        const reprojectTile = pipeline.createTileReprojector(projection, [template], {
          sourceId: crs,
          encoding: 'mlt',
        });
        await reprojectTile('reproj://http://127.0.0.1:4173/tiles/weather/1/0/1.mlt');
        return requests.map((url) => Number(url.match(/weather\/(\d+)\//)?.[1] ?? -1));
      } finally {
        globalThis.fetch = originalFetch;
      }
    }

    return {
      local: await requestedZooms('EPSG:2154', [-9.86, 41.15, 10.38, 51.56]),
      world: await requestedZooms('ESRI:54030', null),
    };
  });

  expect(result.world.length).toBeGreaterThan(0);
  expect(result.world.every((zoom: number) => zoom === 1)).toBe(true);
  // The same z1 output tile covers a small region of France in Lambert-93, so it needs the matching
  // higher-zoom input tiles instead of one coarse z1 world tile.
  expect(result.local.length).toBeGreaterThan(0);
  expect(result.local.every((zoom: number) => zoom >= 4 && zoom <= 14)).toBe(true);
});

test('reprojectStyle keeps an MVT basemap source and forces MLT on the output', async ({ page }) => {
  await page.goto('/proj.html');
  await page.waitForFunction(() => (window as any).__projReady || (window as any).__projError);

  const result = await page.evaluate(async () => {
    const plugin = (window as any).__proj;
    // Shaped like the OpenFreeMap style: an MVT vector source (no encoding — MapLibre's default) plus a raster
    // hillshade, which cannot be reprojected at all.
    const style = {
      version: 8,
      sources: {
        openmaptiles: { type: 'vector', tiles: ['https://tiles.openfreemap.org/planet/{z}/{x}/{y}'] },
        hillshade: { type: 'raster', tiles: ['https://tiles.openfreemap.org/ne2sr/{z}/{x}/{y}.png'], tileSize: 256 },
      },
      layers: [
        { id: 'water', type: 'fill', source: 'openmaptiles', 'source-layer': 'water' },
        { id: 'relief', type: 'raster', source: 'hillshade' },
      ],
    };

    const reprojected = await plugin.reprojectStyle({ style, crs: 'ESRI:54030' });
    const source = reprojected.style.sources.openmaptiles ?? {};
    return {
      sourceIds: Object.keys(reprojected.style.sources),
      layerIds: reprojected.style.layers.map((layer: any) => layer.id),
      tiles: source.tiles ?? null,
      encoding: source.encoding ?? null,
      dropped: reprojected.droppedSources ?? null,
    };
  });

  expect(result.sourceIds).toEqual(['openmaptiles']);
  expect(result.layerIds).toEqual(['water']);
  // The handler answers with MLT, so the source must say so or MapLibre would decode it as MVT.
  expect(result.encoding).toBe('mlt');
  expect(result.tiles[0]).toMatch(/^reproj-/);
  expect(result.dropped).toEqual(['hillshade']);
});

test('reprojectSource accepts an MVT source and rewrites it to MLT', async ({ page }) => {
  await page.goto('/proj.html');
  await page.waitForFunction(() => (window as any).__projReady || (window as any).__projError);

  const result = await page.evaluate(async () => {
    const plugin = (window as any).__proj;
    const rewritten = await plugin.reprojectSource({
      sourceId: 'openmaptiles',
      source: { type: 'vector', tiles: ['https://tiles.openfreemap.org/planet/{z}/{x}/{y}'] },
      crs: 'ESRI:54030',
    });

    return {
      tiles: rewritten.source.tiles,
      encoding: rewritten.source.encoding ?? null,
    };
  });

  expect(result.encoding).toBe('mlt');
  expect(result.tiles).toHaveLength(1);
  expect(result.tiles[0]).toMatch(/^reproj-/);
  expect(result.tiles[0]).toContain('https://tiles.openfreemap.org/planet/{z}/{x}/{y}');
});
