import { expect, test } from '@playwright/test';

// The projection picker's full catalogue comes from proj.db: Earth projected CRS only, no duplicates,
// canonical English names and usable area-of-use bounds.
test('listCrs returns the Earth projected CRS catalogue from proj.db', async ({ page }) => {
  test.setTimeout(120_000);
  await page.goto('/proj.html');
  await page.waitForFunction(() => (window as any).__projReady || (window as any).__projError);
  expect(await page.evaluate(() => (window as any).__projError ?? null)).toBeFalsy();

  const result = await page.evaluate(async () => {
    const plugin: any = await import('/_content/ProjPlugin/ProjPlugin.js');
    const entries = await plugin.listCrs();
    const codes = entries.map((entry: any) => entry.code);
    const unique = new Set(codes).size;
    const byAuthority: Record<string, number> = {};
    for (const code of codes) {
      const authority = String(code).split(':')[0];
      byAuthority[authority] = (byAuthority[authority] ?? 0) + 1;
    }
    const robinson = entries.find((entry: any) => entry.code === 'ESRI:54030');
    const conus = entries.find((entry: any) => entry.code === 'EPSG:5070');
    return {
      count: entries.length,
      unique,
      byAuthority,
      robinson,
      conus,
      geographic: entries.some((entry: any) => entry.code === 'EPSG:4326'),
      badShape: entries.filter((entry: any) =>
        typeof entry.code !== 'string'
        || !entry.code.includes(':')
        || typeof entry.name !== 'string'
        || entry.name.length === 0
        || (entry.bounds !== null
          && (!Array.isArray(entry.bounds)
            || entry.bounds.length !== 4
            || !entry.bounds.every((value: unknown) => typeof value === 'number' && Number.isFinite(value))))).length,
    };
  });

  expect(result.count).toBeGreaterThan(6000);
  expect(result.unique).toBe(result.count);
  expect(result.badShape).toBe(0);
  expect(result.geographic).toBe(false);
  expect(result.byAuthority.EPSG).toBeGreaterThan(5000);
  expect(result.byAuthority.ESRI).toBeGreaterThan(1000);
  expect(result.robinson.name).toBe('World Robinson');
  expect(result.robinson.bounds).toEqual([-180, -90, 180, 90]);
  expect(result.conus.name).toBe('NAD83 / Conus Albers');
});
