import { expect, test } from '@playwright/test';

// End-to-end coverage for the NightLayer plugin module against the real MapLibre bundle.
// Every case reloads fixtures/plugins.html so each map starts with a clean style and state.

test.describe('NightLayer plugin', () => {
  test.beforeEach(async ({ page }) => {
    await page.goto('/plugins.html');
    await page.waitForFunction(() => (window as any).__ready || (window as any).__error);
    expect(await page.evaluate(() => (window as any).__error ?? null)).toBeNull();
  });

  test('attach creates the default GeoJSON source and fill layer', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.nightlayer;
      const map = (window as any).__map;
      await plugin.initialize(map);

      plugin.attach(map);

      const source = map.getSource('nightlayer');
      const data = source.serialize().data;
      const layer = map.getLayer('nightlayer');

      return {
        sourceType: source.serialize().type,
        geometryType: data.geometry.type,
        ringLength: data.geometry.coordinates[0].length,
        layerType: layer.type,
        layerSource: layer.source,
        color: map.getPaintProperty('nightlayer', 'fill-color'),
        opacity: map.getPaintProperty('nightlayer', 'fill-opacity'),
        date: plugin.getDate(map),
        updateInterval: plugin.getUpdateInterval(map),
        opacityState: plugin.getOpacity(map),
      };
    });

    expect(result.sourceType).toBe('geojson');
    expect(result.geometryType).toBe('Polygon');
    expect(result.ringLength).toBeGreaterThan(180);
    expect(result.layerType).toBe('fill');
    expect(result.layerSource).toBe('nightlayer');
    expect(result.color).toBe('#000000');
    expect(result.opacity).toBeCloseTo(0.55, 5);
    expect(result.opacityState).toBeCloseTo(0.55, 5);
    expect(result.date).toBeNull();
    expect(result.updateInterval).toBe(60000);
  });

  test('attach applies every option, respects beforeLayerId and replaces itself', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.nightlayer;
      const map = (window as any).__map;
      await plugin.initialize(map);

      map.addLayer({ id: 'underlay', type: 'background', paint: { 'background-color': '#ffffff' } });

      plugin.attach(map, {
        color: '#102030',
        opacity: 0.25,
        date: '2024-06-21T12:00:00Z',
        updateInterval: 0,
        beforeLayerId: 'underlay',
      });

      const first = {
        order: map.getStyle().layers.map((layer: any) => layer.id),
        color: map.getPaintProperty('nightlayer', 'fill-color'),
        opacity: map.getPaintProperty('nightlayer', 'fill-opacity'),
        date: plugin.getDate(map),
      };

      plugin.attach(map, { color: '#203040', opacity: 0.5 });

      return {
        first,
        replaced: {
          color: map.getPaintProperty('nightlayer', 'fill-color'),
          opacity: map.getPaintProperty('nightlayer', 'fill-opacity'),
          sourceCount: map.getStyle().sources.nightlayer ? 1 : 0,
          layerCount: map.getStyle().layers.filter((layer: any) => layer.id === 'nightlayer').length,
        },
      };
    });

    expect(result.first.order).toEqual(['nightlayer', 'underlay']);
    expect(result.first.color).toBe('#102030');
    expect(result.first.opacity).toBeCloseTo(0.25, 5);
    expect(new Date(result.first.date!).toISOString()).toBe('2024-06-21T12:00:00.000Z');
    expect(result.replaced.color).toBe('#203040');
    expect(result.replaced.opacity).toBeCloseTo(0.5, 5);
    expect(result.replaced.sourceCount).toBe(1);
    expect(result.replaced.layerCount).toBe(1);
  });

  test('setColor and setOpacity update the paint and clamp out-of-range opacity', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.nightlayer;
      const map = (window as any).__map;
      await plugin.initialize(map);
      plugin.attach(map, { date: '2024-06-21T12:00:00Z' });

      plugin.setColor(map, '#112233');
      plugin.setOpacity(map, 0.3);
      const applied = {
        color: map.getPaintProperty('nightlayer', 'fill-color'),
        opacity: map.getPaintProperty('nightlayer', 'fill-opacity'),
        state: plugin.getOpacity(map),
      };

      plugin.setOpacity(map, -1);
      const low = map.getPaintProperty('nightlayer', 'fill-opacity');
      plugin.setOpacity(map, 2);
      const high = map.getPaintProperty('nightlayer', 'fill-opacity');

      return { applied, low, high };
    });

    expect(result.applied.color).toBe('#112233');
    expect(result.applied.opacity).toBeCloseTo(0.3, 5);
    expect(result.applied.state).toBeCloseTo(0.3, 5);
    expect(result.low).toBe(0);
    expect(result.high).toBe(1);
  });

  test('setDate rebuilds the terminator and getSubsolarPoint is accurate without attaching', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.nightlayer;
      const map = (window as any).__map;
      await plugin.initialize(map);

      const contains = (lng: number, lat: number, coordinates: number[][]) => {
        let inside = false;
        for (let i = 0, j = coordinates.length - 1; i < coordinates.length; j = i++) {
          const [xi, yi] = coordinates[i];
          const [xj, yj] = coordinates[j];
          if (((yi > lat) !== (yj > lat))
            && (lng < ((xj - xi) * (lat - yi)) / (yj - yi) + xi)) {
            inside = !inside;
          }
        }

        return inside;
      };

      const juneSubsolar = await plugin.getSubsolarPointForDate(map, '2024-06-21T12:00:00Z');
      const decemberSubsolar = await plugin.getSubsolarPointForDate(map, '2024-12-21T12:00:00Z');
      const equinoxSubsolar = await plugin.getSubsolarPointForDate(map, '2024-03-20T12:00:00Z');

      plugin.attach(map, { date: '2024-06-21T12:00:00Z' });
      const juneRing = map.getSource('nightlayer').serialize().data.geometry.coordinates[0];
      const june = { night: contains(179, -60, juneRing), day: contains(0, -60, juneRing) };

      plugin.setDate(map, '2024-03-20T12:00:00Z');
      const equinoxRing = map.getSource('nightlayer').serialize().data.geometry.coordinates[0];
      const equinox = { night: contains(100, 0, equinoxRing), day: contains(0, 0, equinoxRing) };
      const date = plugin.getDate(map);

      let invalidDate;
      try {
        plugin.setDate(map, 'not-a-date');
      } catch (error) {
        invalidDate = String(error);
      }

      plugin.setDate(map, null);

      return {
        juneSubsolar,
        decemberSubsolar,
        equinoxSubsolar,
        june,
        equinox,
        date,
        dateAfterNull: plugin.getDate(map),
        invalidDate,
      };
    });

    expect(result.juneSubsolar.lat).toBeCloseTo(23.4, 0);
    expect(result.decemberSubsolar.lat).toBeCloseTo(-23.4, 0);
    expect(result.equinoxSubsolar.lat).toBeCloseTo(0, 0);
    expect(result.juneSubsolar.lng).toBeCloseTo(0.5, 0);
    expect(result.decemberSubsolar.lng).toBeCloseTo(-0.5, 0);
    expect(result.june).toEqual({ night: true, day: false });
    expect(result.equinox).toEqual({ night: true, day: false });
    expect(new Date(result.date!).toISOString()).toBe('2024-03-20T12:00:00.000Z');
    expect(result.dateAfterNull).toBeNull();
    expect(result.invalidDate).toContain('Invalid NightLayer date');
  });

  test('refresh replays the timer only while the date follows the clock', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.nightlayer;
      const map = (window as any).__map;
      await plugin.initialize(map);
      plugin.attach(map, { updateInterval: 40 });

      const source = map.getSource('nightlayer');
      const original = source.setData.bind(source);
      let updates = 0;
      source.setData = (data: any) => {
        updates += 1;
        return original(data);
      };

      await new Promise(resolve => setTimeout(resolve, 180));
      const live = updates;

      plugin.setDate(map, '2024-01-01T00:00:00Z');
      const fixed = updates;
      await new Promise(resolve => setTimeout(resolve, 140));
      const afterFixed = updates;

      plugin.setUpdateInterval(map, 0);
      plugin.setDate(map, null);
      const zeroInterval = updates;
      await new Promise(resolve => setTimeout(resolve, 140));
      const afterZeroInterval = updates;

      plugin.setUpdateInterval(map, 40);
      const resumed = updates;
      await new Promise(resolve => setTimeout(resolve, 140));
      const afterResume = updates;

      plugin.detach(map);
      const afterDetach = updates;
      await new Promise(resolve => setTimeout(resolve, 140));

      return { live, fixed, afterFixed, zeroInterval, afterZeroInterval, resumed, afterResume, afterDetach, stopped: updates };
    });

    expect(result.live).toBeGreaterThan(0);
    expect(result.afterFixed).toBe(result.fixed);
    expect(result.afterZeroInterval).toBe(result.zeroInterval);
    expect(result.afterResume).toBeGreaterThan(result.resumed);
    expect(result.stopped).toBe(result.afterDetach);
  });

  test('refresh restores the overlay after a style reload and keeps the option state', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.nightlayer;
      const map = (window as any).__map;
      await plugin.initialize(map);
      plugin.attach(map, { date: '2024-06-21T12:00:00Z', opacity: 0.3 });

      const styleLoaded = new Promise(resolve => map.once('style.load', resolve));
      map.setStyle({ version: 8, sources: {}, layers: [] });
      await styleLoaded;

      const removed = !map.getLayer('nightlayer') && !map.getSource('nightlayer');
      plugin.setOpacity(map, 0.6);
      plugin.refresh(map);

      return {
        removed,
        restoredLayer: Boolean(map.getLayer('nightlayer')),
        restoredSource: Boolean(map.getSource('nightlayer')),
        opacity: map.getPaintProperty('nightlayer', 'fill-opacity'),
      };
    });

    expect(result.removed).toBe(true);
    expect(result.restoredLayer).toBe(true);
    expect(result.restoredSource).toBe(true);
    expect(result.opacity).toBeCloseTo(0.6, 5);
  });

  test('detach, dispose and reattach are isolated per map', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.nightlayer;
      const map = (window as any).__map;
      const map2 = (window as any).__map2;
      await plugin.initialize(map);
      await plugin.initialize(map2);

      plugin.attach(map, { color: '#ff0000', date: '2024-06-21T12:00:00Z' });
      plugin.attach(map2, { color: '#0000ff' });

      const independent = {
        first: plugin.getDate(map),
        second: plugin.getDate(map2),
        colors: [
          map.getPaintProperty('nightlayer', 'fill-color'),
          map2.getPaintProperty('nightlayer', 'fill-color'),
        ],
      };

      plugin.detach(map);
      plugin.detach(map);
      const afterFirstDetach = {
        first: Boolean(map.getLayer('nightlayer')),
        second: Boolean(map2.getLayer('nightlayer')),
      };
      plugin.attach(map);
      const reattached = Boolean(map.getLayer('nightlayer'));

      plugin.dispose(map2);
      plugin.dispose(map2);

      return {
        independent,
        afterFirstDetach,
        reattached,
        afterSecondDetach: Boolean(map2.getLayer('nightlayer')),
        firstStillAttached: Boolean(map.getLayer('nightlayer')),
      };
    });

    expect(result.independent.first).not.toBeNull();
    expect(result.independent.second).toBeNull();
    expect(result.independent.colors).toEqual(['#ff0000', '#0000ff']);
    expect(result.afterFirstDetach).toEqual({ first: false, second: true });
    expect(result.reattached).toBe(true);
    expect(result.afterSecondDetach).toBe(false);
    expect(result.firstStillAttached).toBe(true);
  });

  test('members throw without a map, and options survive attach without a date', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.nightlayer;
      const map = (window as any).__map;
      await plugin.initialize(map);

      plugin.attach(map, { color: '#abcdef', opacity: 0.4, updateInterval: 0 });
      const state = {
        color: map.getPaintProperty('nightlayer', 'fill-color'),
        opacity: map.getPaintProperty('nightlayer', 'fill-opacity'),
        date: plugin.getDate(map),
        updateInterval: plugin.getUpdateInterval(map),
      };

      let error = '';
      try {
        plugin.setDate(null, null);
      } catch (caught) {
        error = String(caught);
      }

      plugin.detach(map);
      const removed = !map.getLayer('nightlayer') && !map.getSource('nightlayer');

      return { state, error, removed };
    });

    expect(result.state).toEqual({
      color: '#abcdef',
      opacity: 0.4,
      date: null,
      updateInterval: 0,
    });
    expect(result.error).toContain('NightLayer plugin is not initialized');
    expect(result.removed).toBe(true);
  });
});
