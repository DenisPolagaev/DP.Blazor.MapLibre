import { expect, test } from '@playwright/test';

test.describe('GeoGrid plugin', () => {
  test.beforeEach(async ({ page }) => {
    await page.goto('/plugins.html');
    await page.waitForFunction(() => (window as any).__ready || (window as any).__error);
    expect(await page.evaluate(() => (window as any).__error ?? null)).toBeNull();
  });

  test('initialize loads geogrid.css once and add creates both layers and sources', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.geogrid;
      const map = (window as any).__map;
      await Promise.all([plugin.initialize(), plugin.initialize()]);

      plugin.add(map, { gridDensityDegrees: 10 });
      await new Promise(resolve => setTimeout(resolve, 80));

      const links = document.querySelectorAll('link[data-maplibre-asset="geogrid"]');
      return {
        links: links.length,
        layers: [
          'geo-grid_parallers',
          'geo-grid_meridians',
        ].filter(id => Boolean(map.getLayer(id))),
        sources: [
          'geo-grid_parallers_source',
          'geo-grid_meridians_source',
        ].filter(id => Boolean(map.getSource(id))),
        parallels: map.getSource('geo-grid_parallers_source').serialize().data.coordinates.length,
        meridians: map.getSource('geo-grid_meridians_source').serialize().data.coordinates.length,
        color: map.getPaintProperty('geo-grid_parallers', 'line-color'),
        width: map.getPaintProperty('geo-grid_parallers', 'line-width'),
      };
    });

    expect(result.links).toBe(1);
    expect(result.layers).toEqual(['geo-grid_parallers', 'geo-grid_meridians']);
    expect(result.sources).toEqual(['geo-grid_parallers_source', 'geo-grid_meridians_source']);
    expect(result.parallels).toBeGreaterThan(0);
    expect(result.meridians).toBeGreaterThan(0);
    expect(result.color).toBe('#000000');
    expect(result.width).toBe(1);
  });

  test('add applies line/label styles, density, beforeLayerId and replaces the grid', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.geogrid;
      const map = (window as any).__map;
      await plugin.initialize();

      map.addLayer({ id: 'underlay', type: 'background', paint: { 'background-color': '#fff' } });

      plugin.add(map, {
        beforeLayerId: 'underlay',
        gridDensityDegrees: 10,
        gridStyle: { color: '#ff0000', width: 2, dasharray: [2, 3] },
        labelStyle: { color: '#00ff00', fontSize: '14px' },
        zoomLevelRange: [0, 14],
      });
      await new Promise(resolve => setTimeout(resolve, 80));

      const styled = {
        order: map.getStyle().layers.map((layer: any) => layer.id),
        color: map.getPaintProperty('geo-grid_parallers', 'line-color'),
        width: map.getPaintProperty('geo-grid_parallers', 'line-width'),
        dash: map.getPaintProperty('geo-grid_parallers', 'line-dasharray'),
        parallels: map.getSource('geo-grid_parallers_source').serialize().data.coordinates.length,
      };

      plugin.add(map, { gridDensityDegrees: 45 });
      await new Promise(resolve => setTimeout(resolve, 80));

      const replaced = {
        layers: map.getStyle().layers.filter((layer: any) => layer.id.startsWith('geo-grid_')).length,
        sources: Object.keys(map.getStyle().sources).filter(id => id.startsWith('geo-grid_')).length,
        parallels: map.getSource('geo-grid_parallers_source').serialize().data.coordinates.length,
      };

      return { styled, replaced };
    });

    expect(result.styled.order).toEqual(['geo-grid_parallers', 'geo-grid_meridians', 'underlay']);
    expect(result.styled.color).toBe('#ff0000');
    expect(result.styled.width).toBe(2);
    expect(result.styled.dash).toEqual([2, 3]);
    expect(result.styled.parallels).toBeGreaterThan(0);
    expect(result.replaced.layers).toBe(2);
    expect(result.replaced.sources).toBe(2);
    expect(result.replaced.parallels).toBeLessThanOrEqual(result.styled.parallels);
  });

  test('labelFormat presets change the rendered edge labels', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.geogrid;
      const map = (window as any).__map;
      await plugin.initialize();

      plugin.add(map, { gridDensityDegrees: 10, labelFormat: 'IntegerDegrees' });
      await new Promise(resolve => setTimeout(resolve, 150));
      const integerLabels = Array.from(document.querySelectorAll('.geogrid__label'))
        .map((label: any) => label.textContent?.trim());

      plugin.add(map, { gridDensityDegrees: 10, labelFormat: 'Default' });
      await new Promise(resolve => setTimeout(resolve, 150));
      const defaultLabels = Array.from(document.querySelectorAll('.geogrid__label'))
        .map((label: any) => label.textContent?.trim());

      return { integerLabels, defaultLabels };
    });

    expect(result.integerLabels.length).toBeGreaterThan(0);
    expect(result.integerLabels.every(label => /^-?\d+$/.test(label ?? ''))).toBe(true);
    expect(result.defaultLabels.some(label => (label ?? '').includes('°'))).toBe(true);
  });

  test('remove is idempotent and grids are isolated per map', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.geogrid;
      const map = (window as any).__map;
      const map2 = (window as any).__map2;
      await plugin.initialize();

      plugin.add(map, { gridDensityDegrees: 10 });
      plugin.add(map2, { gridDensityDegrees: 20 });
      await new Promise(resolve => setTimeout(resolve, 80));

      const both = {
        first: Boolean(map.getLayer('geo-grid_parallers')),
        second: Boolean(map2.getLayer('geo-grid_parallers')),
      };

      plugin.remove(map);
      plugin.remove(map);
      const afterFirst = {
        first: Boolean(map.getLayer('geo-grid_parallers')),
        second: Boolean(map2.getLayer('geo-grid_parallers')),
      };

      plugin.dispose(map2);
      plugin.dispose(map2);

      return {
        both,
        afterFirst,
        afterSecond: Boolean(map2.getLayer('geo-grid_parallers')),
        stylesheet: document.querySelectorAll('link[data-maplibre-asset="geogrid"]').length,
      };
    });

    expect(result.both).toEqual({ first: true, second: true });
    expect(result.afterFirst).toEqual({ first: false, second: true });
    expect(result.afterSecond).toBe(false);
    expect(result.stylesheet).toBe(1);
  });
});
