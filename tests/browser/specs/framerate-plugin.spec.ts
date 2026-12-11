import { expect, test } from '@playwright/test';

// End-to-end coverage for the Framerate plugin module.

test.describe('Framerate plugin', () => {
  test.beforeEach(async ({ page }) => {
    await page.goto('/plugins.html');
    await page.waitForFunction(() => (window as any).__ready || (window as any).__error);
    expect(await page.evaluate(() => (window as any).__error ?? null)).toBeNull();
  });

  test('initialize loads its stylesheet once and addControl uses the top-right default', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.framerate;
      const map = (window as any).__map;
      await Promise.all([plugin.initialize(map), plugin.initialize(map)]);
      await plugin.initialize(map);

      const links = document.querySelectorAll('link[data-maplibre-asset="framerate-plugin"]');
      const before = document.querySelectorAll('.maplibregl-ctrl-fps').length;
      await plugin.addControl(map);

      const control = document.querySelector('.maplibregl-ctrl-fps') as HTMLElement;
      const canvas = control.querySelector('canvas') as HTMLCanvasElement;

      return {
        links: links.length,
        before,
        after: document.querySelectorAll('.maplibregl-ctrl-fps').length,
        topRight: document.querySelectorAll('.maplibregl-ctrl-top-right .maplibregl-ctrl-fps').length,
        text: control.textContent,
        hasCanvas: Boolean(canvas),
      };
    });

    expect(result.links).toBe(1);
    expect(result.before).toBe(0);
    expect(result.after).toBe(1);
    expect(result.topRight).toBe(1);
    expect(result.text).toContain('Waiting:');
    expect(result.hasCanvas).toBe(true);
  });

  test('addControl applies options and position, and replaces an existing control', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.framerate;
      const map = (window as any).__map;
      await plugin.initialize(map);

      await plugin.addControl(map, {
        width: 80,
        graphHeight: 40,
        barWidth: 2,
        background: 'rgba(1, 2, 3, 0.5)',
        color: '#abcdef',
      }, 'bottom-right');

      const control = document.querySelector('.maplibregl-ctrl-fps') as HTMLElement;
      const canvas = control.querySelector('canvas') as HTMLCanvasElement;
      const first = {
        bottomRight: document.querySelectorAll('.maplibregl-ctrl-bottom-right .maplibregl-ctrl-fps').length,
        width: canvas.width,
        height: canvas.height,
        background: control.style.backgroundColor,
        color: (control.firstElementChild as HTMLElement).style.color,
      };

      await plugin.addControl(map, { width: 100, graphHeight: 50 }, 'top-left');
      const replaced = {
        count: document.querySelectorAll('.maplibregl-ctrl-fps').length,
        topLeft: document.querySelectorAll('.maplibregl-ctrl-top-left .maplibregl-ctrl-fps').length,
        bottomRight: document.querySelectorAll('.maplibregl-ctrl-bottom-right .maplibregl-ctrl-fps').length,
      };

      return { first, replaced };
    });

    expect(result.first.bottomRight).toBe(1);
    expect(result.first.width).toBe(80);
    expect(result.first.height).toBe(40);
    expect(result.first.background).toBe('rgba(1, 2, 3, 0.5)');
    expect(result.first.color).toBe('rgb(171, 205, 239)');
    expect(result.replaced).toEqual({ count: 1, topLeft: 1, bottomRight: 0 });
  });

  test('removeControl is idempotent and per-map controls stay isolated', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.framerate;
      const map = (window as any).__map;
      const map2 = (window as any).__map2;
      await plugin.initialize(map);
      await plugin.initialize(map2);

      await plugin.addControl(map, undefined, 'top-left');
      await plugin.addControl(map2, undefined, 'bottom-right');
      const both = {
        total: document.querySelectorAll('.maplibregl-ctrl-fps').length,
        first: document.querySelectorAll('.maplibregl-ctrl-top-left .maplibregl-ctrl-fps').length,
        second: document.querySelectorAll('.maplibregl-ctrl-bottom-right .maplibregl-ctrl-fps').length,
      };

      plugin.removeControl(map);
      plugin.removeControl(map);
      const afterFirst = {
        total: document.querySelectorAll('.maplibregl-ctrl-fps').length,
        second: document.querySelectorAll('.maplibregl-ctrl-bottom-right .maplibregl-ctrl-fps').length,
      };

      plugin.removeControl(map2);
      const afterSecond = document.querySelectorAll('.maplibregl-ctrl-fps').length;

      return { both, afterFirst, afterSecond };
    });

    expect(result.both).toEqual({ total: 2, first: 1, second: 1 });
    expect(result.afterFirst).toEqual({ total: 1, second: 1 });
    expect(result.afterSecond).toBe(0);
  });
});
