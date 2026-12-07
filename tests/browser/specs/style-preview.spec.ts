import { expect, test } from '@playwright/test';
import fs from 'node:fs';
import path from 'node:path';

// Manual preview, not part of the CI suite: set PREVIEW_OUT to write the artifacts.
//   $env:PREVIEW_OUT = '<repo>/docs/design/map-style-preview'
//   npx playwright test specs/style-preview.spec.ts
const out = process.env.PREVIEW_OUT;

test.describe('map style preview', () => {
  test.skip(!out, 'preview-only: set PREVIEW_OUT to write the comparison artifacts');

  test('renders blend modes and Oklab ramps on the real engine', async ({ page }) => {
    const consoleErrors: string[] = [];
    page.on('console', (message) => {
      if (message.type() === 'error') {
        consoleErrors.push(message.text());
      }
    });

    await page.setViewportSize({ width: 1440, height: 1200 });
    await page.goto('/style-preview.html');
    await page.waitForFunction(
      () => (window as any).__ready === true || Boolean((window as any).__error),
      undefined,
      { timeout: 180_000 });

    expect(await page.evaluate(() => (window as any).__error ?? null)).toBeNull();

    // A rejected style expression would drop the layer, so a rendered feature proves that
    // `interpolate-oklab` was accepted by the engine.
    const checks = await page.evaluate(() => (window as any).__checks);
    expect(checks.renderedFields).toBeGreaterThan(0);
    expect(checks.renderedRamp).toBeGreaterThan(0);
    expect(checks.renderedOklabTemp).toBeGreaterThan(0);

    const metrics = await page.evaluate(() => (window as any).__metrics);
    fs.mkdirSync(out!, { recursive: true });
    fs.writeFileSync(path.join(out!, 'metrics.json'), `${JSON.stringify(metrics, null, 2)}\n`);

    await page.locator('#oklab-figure').screenshot({ path: path.join(out!, 'oklab.png') });
    await page.locator('#blend-figure').screenshot({ path: path.join(out!, 'blend.png') });
    await page.screenshot({ path: path.join(out!, 'report.png'), fullPage: true });

    expect(consoleErrors.filter((text) => /interpolat|fill-color|Unknown expression/i.test(text))).toEqual([]);
  });
});
