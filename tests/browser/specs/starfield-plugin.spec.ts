import { expect, test } from '@playwright/test';

test.describe('Starfield plugin', () => {
  test.beforeEach(async ({ page }) => {
    await page.goto('/plugins.html');
    await page.waitForFunction(() => (window as any).__ready || (window as any).__error);
    expect(await page.evaluate(() => (window as any).__error ?? null)).toBeNull();
  });

  test('initialize loads the stylesheet once and attach creates both backdrop layers', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.starfield;
      const map = (window as any).__map;
      await Promise.all([plugin.initialize(map), plugin.initialize(map)]);
      await plugin.initialize(map);

      plugin.attach(map, { starCount: 20, glowIntensity: 0.4 });
      const attached = {
        links: document.querySelectorAll('link[data-maplibre-asset="DP.Blazor.MapLibre.StarfieldPlugin"]').length,
        layers: document.querySelectorAll('.maplibre-starfield-layer').length,
        glow: document.querySelectorAll('.maplibre-starfield-glow').length,
        hostClass: Boolean(document.querySelector('.maplibre-starfield-host')),
      };

      plugin.updateConfig(map, { glowIntensity: 0.8, starCount: 40 });
      plugin.detach(map);
      const detached = {
        layers: document.querySelectorAll('.maplibre-starfield-layer').length,
        glow: document.querySelectorAll('.maplibre-starfield-glow').length,
        hostClass: Boolean(document.querySelector('.maplibre-starfield-host')),
      };

      plugin.dispose(map);
      plugin.dispose(map);
      return { attached, detached, stylesheet: document.querySelectorAll('link[data-maplibre-asset="DP.Blazor.MapLibre.StarfieldPlugin"]').length };
    });

    expect(result.attached.links).toBe(1);
    expect(result.attached.layers).toBe(1);
    expect(result.attached.glow).toBe(1);
    expect(result.attached.hostClass).toBe(true);
    expect(result.detached).toEqual({ layers: 0, glow: 0, hostClass: false });
    expect(result.stylesheet).toBe(1);
  });

  test('attach replaces the previous backdrop', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.starfield;
      const map = (window as any).__map;
      await plugin.initialize(map);

      plugin.attach(map, { starCount: 10 });
      plugin.attach(map, { starCount: 30 });

      return {
        layers: document.querySelectorAll('.maplibre-starfield-layer').length,
        glow: document.querySelectorAll('.maplibre-starfield-glow').length,
        canvases: document.querySelectorAll('.maplibre-starfield-layer canvas').length,
      };
    });

    expect(result.layers).toBe(1);
    expect(result.glow).toBe(1);
    expect(result.canvases).toBe(1);
  });

  test('custom containers are used instead of owned layers and survive detach', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.starfield;
      const map = (window as any).__map;
      await plugin.initialize(map);

      const starfield = document.createElement('div');
      starfield.id = 'custom-starfield';
      const glow = document.createElement('div');
      glow.id = 'custom-glow';
      document.body.append(starfield, glow);

      plugin.attach(map, {
        starfieldContainerId: 'custom-starfield',
        glowContainerId: 'custom-glow',
        starCount: 20,
      });

      const attached = {
        ownedLayers: document.querySelectorAll('.maplibre-starfield-layer').length,
        starfieldChildren: starfield.children.length,
        glowChildren: glow.children.length,
      };

      plugin.detach(map);
      const detached = {
        starfieldExists: Boolean(document.querySelector('#custom-starfield')),
        glowExists: Boolean(document.querySelector('#custom-glow')),
        starfieldChildren: starfield.children.length,
        glowChildren: glow.children.length,
      };

      starfield.remove();
      glow.remove();
      return { attached, detached };
    });

    expect(result.attached.ownedLayers).toBe(0);
    expect(result.attached.starfieldChildren).toBeGreaterThan(0);
    expect(result.attached.glowChildren).toBeGreaterThan(0);
    expect(result.detached).toEqual({
      starfieldExists: true,
      glowExists: true,
      starfieldChildren: 0,
      glowChildren: 0,
    });
  });

  test('attach rejects a missing custom container', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.starfield;
      const map = (window as any).__map;
      await plugin.initialize(map);

      try {
        plugin.attach(map, {
          starfieldContainerId: 'missing-starfield',
          glowContainerId: 'missing-glow',
        });
        return 'no-error';
      } catch (error) {
        return String(error);
      }
    });

    expect(result).toContain('Starfield container "missing-starfield" was not found');
  });

  test('backdrops are isolated per map', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.starfield;
      const map = (window as any).__map;
      const map2 = (window as any).__map2;
      await plugin.initialize(map);
      await plugin.initialize(map2);

      const makeContainers = (prefix: string) => {
        const starfield = document.createElement('div');
        starfield.id = `${prefix}-starfield`;
        const glow = document.createElement('div');
        glow.id = `${prefix}-glow`;
        document.body.append(starfield, glow);
        return { starfield, glow };
      };

      const first = makeContainers('first');
      const second = makeContainers('second');

      plugin.attach(map, {
        starfieldContainerId: first.starfield.id,
        glowContainerId: first.glow.id,
        starCount: 10,
      });
      plugin.attach(map2, {
        starfieldContainerId: second.starfield.id,
        glowContainerId: second.glow.id,
        starCount: 20,
      });
      const both = {
        first: first.starfield.children.length > 0,
        second: second.starfield.children.length > 0,
      };

      plugin.detach(map);
      const afterFirst = {
        first: first.starfield.children.length,
        second: second.starfield.children.length,
      };

      plugin.detach(map2);
      for (const element of [first.starfield, first.glow, second.starfield, second.glow]) {
        element.remove();
      }

      return { both, afterFirst, afterSecond: second.starfield.children.length };
    });

    expect(result.both).toEqual({ first: true, second: true });
    expect(result.afterFirst).toEqual({ first: 0, second: expect.any(Number) });
    expect(result.afterFirst.second).toBeGreaterThan(0);
    expect(result.afterSecond).toBe(0);
  });
});
