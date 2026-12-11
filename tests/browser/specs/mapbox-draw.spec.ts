import { expect, test } from '@playwright/test';

// The reference plugin from the examples solution: loads its UMD dependencies itself and cleans up.

async function openHarness(page: import('@playwright/test').Page) {
  await page.goto('/mapbox-draw.html');
  await page.waitForFunction(() => (window as any).__ready || (window as any).__error);
  expect(await page.evaluate(() => (window as any).__error ?? null)).toBeNull();
}

test.describe('Mapbox GL Draw reference plugin', () => {
  test('initialize loads the UMD bundles and addFeature requires the control', async ({ page }) => {
    await openHarness(page);

    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugin;
      const map = (window as any).__map;
      const reference = { invokeMethodAsync: async () => undefined };

      const before = {
        draw: Boolean((globalThis as any).MapboxDraw),
        turf: Boolean((globalThis as any).turf),
      };

      await Promise.all([plugin.initialize(map, reference), plugin.initialize(map, reference)]);

      let error = '';
      try {
        plugin.addFeature(map, {
          type: 'Feature',
          properties: {},
          geometry: { type: 'Point', coordinates: [0, 0] },
        });
      } catch (caught) {
        error = String(caught);
      }

      return {
        before,
        after: {
          draw: Boolean((globalThis as any).MapboxDraw),
          turf: Boolean((globalThis as any).turf),
        },
        error,
      };
    });

    expect(result.after).toEqual({ draw: true, turf: true });
    expect(result.error).toContain('Mapbox Draw is not initialized');
  });

  test('addControl creates the control, addFeature adds data and removeControl cleans up', async ({ page }) => {
    await openHarness(page);

    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugin;
      const map = (window as any).__map;
      await plugin.initialize(map, { invokeMethodAsync: async () => undefined });

      plugin.addControl(map, {
        displayControlsDefault: false,
        controls: { point: true, polygon: true, trash: true },
        defaultMode: 'draw_polygon',
      });
      const added = {
        controls: document.querySelectorAll('.maplibregl-ctrl-group').length,
        drawLoaded: Boolean((globalThis as any).MapboxDraw),
        turfLoaded: Boolean((globalThis as any).turf),
      };

      plugin.addFeature(map, {
        type: 'Feature',
        properties: {},
        geometry: {
          type: 'Polygon',
          coordinates: [[[0, 0], [1, 0], [1, 1], [0, 0]]],
        },
      });
      await new Promise(resolve => setTimeout(resolve, 80));

      const hot = map.getSource('mapbox-gl-draw-hot');
      const cold = map.getSource('mapbox-gl-draw-cold');
      const dataFeatures =
        (hot?.serialize().data?.features.length ?? 0)
        + (cold?.serialize().data?.features.length ?? 0);

      plugin.removeControl(map);
      plugin.removeControl(map);

      return {
        added,
        dataFeatures,
        afterRemove: document.querySelectorAll('.maplibregl-ctrl-group').length,
        hotAfterRemove: Boolean(map.getSource('mapbox-gl-draw-hot')),
      };
    });

    expect(result.added.controls).toBeGreaterThan(0);
    expect(result.added.drawLoaded).toBe(true);
    expect(result.added.turfLoaded).toBe(true);
    expect(result.dataFeatures).toBe(1);
    expect(result.afterRemove).toBe(0);
    expect(result.hotAfterRemove).toBe(false);
  });

  test('addControl replaces the previous control without leaking it', async ({ page }) => {
    await openHarness(page);

    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugin;
      const map = (window as any).__map;
      await plugin.initialize(map, { invokeMethodAsync: async () => undefined });

      plugin.addControl(map, { controls: { point: true } });
      plugin.addControl(map, { controls: { polygon: true } });

      return {
        controls: document.querySelectorAll('.maplibregl-ctrl-group').length,
      };
    });

    expect(result.controls).toBeGreaterThan(0);
    // Both MapLibre and Mapbox Draw add wrapper nodes; exactly one draw control should remain.
    expect(result.controls).toBeLessThanOrEqual(2);
  });

  test('draw events notify the .NET reference and removal stops the notifications', async ({ page }) => {
    await openHarness(page);

    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugin;
      const map = (window as any).__map;
      const calls: any[] = [];
      await plugin.initialize(map, {
        invokeMethodAsync: async (...args: any[]) => {
          calls.push(args);
        },
      });

      plugin.addControl(map, { controls: { point: true } });
      plugin.addFeature(map, {
        type: 'Feature',
        properties: {},
        geometry: { type: 'Point', coordinates: [0, 0] },
      });

      map.fire('draw.create');
      map.fire('draw.update');
      await new Promise(resolve => setTimeout(resolve, 30));

      const beforeRemove = calls.slice();
      plugin.removeControl(map);
      map.fire('draw.delete');
      await new Promise(resolve => setTimeout(resolve, 30));

      return {
        beforeRemove,
        afterRemove: calls.length,
      };
    });

    expect(result.beforeRemove).toHaveLength(2);
    expect(result.beforeRemove[0][0]).toBe('OnDrawUpdateCallback');
    expect(result.beforeRemove[0][1].features).toHaveLength(1);
    expect(result.beforeRemove[0][2]).toBe('draw.create');
    expect(result.beforeRemove[1][2]).toBe('draw.update');
    expect(result.afterRemove).toBe(2);
  });
});
