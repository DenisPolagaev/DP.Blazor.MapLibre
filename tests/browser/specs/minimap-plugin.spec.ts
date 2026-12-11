import { expect, test } from '@playwright/test';

const emptyStyle = { version: 8, sources: {}, layers: [] };

test.describe('Minimap plugin', () => {
  test.beforeEach(async ({ page }) => {
    await page.goto('/plugins.html');
    await page.waitForFunction(() => (window as any).__ready || (window as any).__error);
    expect(await page.evaluate(() => (window as any).__error ?? null)).toBeNull();
  });

  test('initialize loads the stylesheet once and addControl uses bottom-left defaults', async ({ page }) => {
    const result = await page.evaluate(async (style) => {
      const plugin = (window as any).__plugins.minimap;
      const map = (window as any).__map;
      await Promise.all([plugin.initialize(map), plugin.initialize(map)]);
      await plugin.initialize(map);

      const links = document.querySelectorAll('link[data-maplibre-asset="minimap-plugin"]');
      await plugin.addControl(map, { style });
      await new Promise(resolve => setTimeout(resolve, 150));

      const control = document.querySelector('.maplibregl-ctrl-minimap') as HTMLElement;
      return {
        links: links.length,
        controls: document.querySelectorAll('.maplibregl-ctrl-minimap').length,
        bottomLeft: document.querySelectorAll('.maplibregl-ctrl-bottom-left .maplibregl-ctrl-minimap').length,
        width: control.style.width,
        height: control.style.height,
        id: control.id,
        hasCanvas: Boolean(control.querySelector('canvas')),
      };
    }, emptyStyle);

    expect(result.links).toBe(1);
    expect(result.controls).toBe(1);
    expect(result.bottomLeft).toBe(1);
    expect(result.width).toBe('320px');
    expect(result.height).toBe('180px');
    expect(result.id).toBe('maplibregl-minimap');
    expect(result.hasCanvas).toBe(true);
  });

  test('addControl applies custom size, id, center and position', async ({ page }) => {
    const result = await page.evaluate(async (style) => {
      const plugin = (window as any).__plugins.minimap;
      const map = (window as any).__map;
      await plugin.initialize(map);

      await plugin.addControl(map, {
        style,
        width: '140px',
        height: '110px',
        id: 'spec-minimap',
        center: { lng: 10, lat: 20 },
        zoom: 3,
        zoomLevels: [
          { parentZoom: 18, minimapZoom: 14, targetZoom: 16 },
          [10, 6, 8],
        ],
      }, 'top-left');
      await new Promise(resolve => setTimeout(resolve, 150));

      const control = document.querySelector('#spec-minimap') as HTMLElement;
      return {
        exists: Boolean(control),
        width: control?.style.width ?? '',
        height: control?.style.height ?? '',
        topLeft: document.querySelectorAll('.maplibregl-ctrl-top-left #spec-minimap').length,
        hasCanvas: Boolean(control?.querySelector('canvas')),
      };
    }, emptyStyle);

    expect(result).toEqual({
      exists: true,
      width: '140px',
      height: '110px',
      topLeft: 1,
      hasCanvas: true,
    });
  });

  test('addControl replaces the previous minimap and removeControl is idempotent', async ({ page }) => {
    const result = await page.evaluate(async (style) => {
      const plugin = (window as any).__plugins.minimap;
      const map = (window as any).__map;
      await plugin.initialize(map);

      await plugin.addControl(map, { style, id: 'first-minimap' });
      await plugin.addControl(map, { style, id: 'second-minimap' });

      const replaced = {
        count: document.querySelectorAll('.maplibregl-ctrl-minimap').length,
        first: Boolean(document.querySelector('#first-minimap')),
        second: Boolean(document.querySelector('#second-minimap')),
      };

      plugin.removeControl(map);
      plugin.removeControl(map);
      const removed = document.querySelectorAll('.maplibregl-ctrl-minimap').length;

      return { replaced, removed };
    }, emptyStyle);

    expect(result.replaced).toEqual({ count: 1, first: false, second: true });
    expect(result.removed).toBe(0);
  });

  test('controls are isolated per map', async ({ page }) => {
    const result = await page.evaluate(async (style) => {
      const plugin = (window as any).__plugins.minimap;
      const map = (window as any).__map;
      const map2 = (window as any).__map2;
      await plugin.initialize(map);
      await plugin.initialize(map2);

      await plugin.addControl(map, { style, id: 'minimap-a' });
      await plugin.addControl(map2, { style, id: 'minimap-b' });
      const both = document.querySelectorAll('.maplibregl-ctrl-minimap').length;

      plugin.removeControl(map);
      const afterFirst = {
        total: document.querySelectorAll('.maplibregl-ctrl-minimap').length,
        first: Boolean(document.querySelector('#minimap-a')),
        second: Boolean(document.querySelector('#minimap-b')),
      };

      plugin.removeControl(map2);
      return { both, afterFirst, afterSecond: document.querySelectorAll('.maplibregl-ctrl-minimap').length };
    }, emptyStyle);

    expect(result.both).toBe(2);
    expect(result.afterFirst).toEqual({ total: 1, first: false, second: true });
    expect(result.afterSecond).toBe(0);
  });
});
