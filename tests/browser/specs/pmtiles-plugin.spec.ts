import { expect, test } from '@playwright/test';

test.describe('Pmtiles plugin', () => {
  test.beforeEach(async ({ page }) => {
    await page.goto('/plugins.html');
    await page.waitForFunction(() => (window as any).__ready || (window as any).__error);
    expect(await page.evaluate(() => (window as any).__error ?? null)).toBeNull();
  });

  test('initialize registers the protocol once and counts every reference', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.pmtiles;
      const maplibregl = (window as any).maplibregl;

      const originalAdd = maplibregl.addProtocol.bind(maplibregl);
      const originalRemove = maplibregl.removeProtocol.bind(maplibregl);
      let adds = 0;
      let removes = 0;
      maplibregl.addProtocol = (...args: any[]) => {
        adds += 1;
        return originalAdd(...args);
      };
      maplibregl.removeProtocol = (...args: any[]) => {
        removes += 1;
        return originalRemove(...args);
      };

      await Promise.all([plugin.initialize(), plugin.initialize()]);
      await plugin.initialize();

      return {
        adds,
        removes,
        refCount: (globalThis as any).__blazorMapLibrePmtiles.refCount,
        hasRegistration: Boolean((globalThis as any).__blazorMapLibrePmtiles.registration),
      };
    });

    expect(result.adds).toBe(1);
    expect(result.removes).toBe(0);
    expect(result.refCount).toBe(3);
    expect(result.hasRegistration).toBe(true);
  });

  test('dispose releases one reference at a time and re-registers after the last one', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.pmtiles;
      const maplibregl = (window as any).maplibregl;

      const originalAdd = maplibregl.addProtocol.bind(maplibregl);
      const originalRemove = maplibregl.removeProtocol.bind(maplibregl);
      let adds = 0;
      let removes = 0;
      maplibregl.addProtocol = (...args: any[]) => {
        adds += 1;
        return originalAdd(...args);
      };
      maplibregl.removeProtocol = (...args: any[]) => {
        removes += 1;
        return originalRemove(...args);
      };

      await plugin.initialize();
      await plugin.initialize();
      plugin.dispose();

      const afterFirst = {
        refCount: (globalThis as any).__blazorMapLibrePmtiles.refCount,
        registration: Boolean((globalThis as any).__blazorMapLibrePmtiles.registration),
        removes,
      };

      plugin.dispose();
      const afterSecond = {
        refCount: (globalThis as any).__blazorMapLibrePmtiles.refCount,
        registration: Boolean((globalThis as any).__blazorMapLibrePmtiles.registration),
        removes,
      };

      plugin.dispose();
      await plugin.initialize();
      const afterReinitialize = {
        refCount: (globalThis as any).__blazorMapLibrePmtiles.refCount,
        adds,
        removes,
      };

      return { afterFirst, afterSecond, afterReinitialize };
    });

    expect(result.afterFirst).toEqual({ refCount: 1, registration: true, removes: 0 });
    expect(result.afterSecond).toEqual({ refCount: 0, registration: false, removes: 1 });
    expect(result.afterReinitialize).toEqual({ refCount: 1, adds: 2, removes: 1 });
  });

  test('dispose before initialize and extra dispose calls are no-ops', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.pmtiles;
      plugin.dispose();
      plugin.dispose();
      plugin.dispose();

      const state = (globalThis as any).__blazorMapLibrePmtiles;
      return {
        refCount: state?.refCount ?? 0,
        registration: state?.registration ?? null,
      };
    });

    expect(result.refCount).toBe(0);
    expect(result.registration).toBeNull();
  });

  test('getArchiveInfo does not cache failed reads', async ({ page }) => {
    let requests = 0;
    await page.route('**/missing.pmtiles', async route => {
      requests += 1;
      await route.fulfill({ status: 404, body: 'not found' });
    });

    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.pmtiles;
      const read = async () => {
        try {
          await plugin.getArchiveInfo('http://127.0.0.1:4173/missing.pmtiles');
          return 'resolved';
        } catch (error) {
          return String(error);
        }
      };

      return { first: await read(), second: await read() };
    });

    expect(requests).toBe(2);
    expect(result.first).toContain('404');
    expect(result.second).toContain('404');
  });
});
