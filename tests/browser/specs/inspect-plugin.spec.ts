import { expect, test } from '@playwright/test';

// End-to-end coverage for the Inspect plugin module against the real MapLibre bundle.

test.describe('Inspect plugin', () => {
  test.beforeEach(async ({ page }) => {
    await page.goto('/plugins.html');
    await page.waitForFunction(() => (window as any).__ready || (window as any).__error);
    expect(await page.evaluate(() => (window as any).__error ?? null)).toBeNull();
  });

  test('initialize loads the package stylesheet exactly once', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.inspect;
      await Promise.all([plugin.initialize(), plugin.initialize()]);
      await plugin.initialize();

      const links = Array.from(
        document.querySelectorAll('link[data-maplibre-asset="maplibre-gl-inspect"]'),
      ) as HTMLLinkElement[];

      return {
        count: links.length,
        href: links[0]?.href ?? '',
      };
    });

    expect(result.count).toBe(1);
    expect(result.href).toContain('/InspectPlugin/inspect/style.css');
  });

  test('addControl uses the top-right default and removeControl cleans the DOM', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.inspect;
      const map = (window as any).__map;
      await plugin.initialize();

      const before = document.querySelectorAll('.maplibregl-ctrl-inspect').length;
      plugin.addControl(map);
      const added = {
        buttons: document.querySelectorAll('.maplibregl-ctrl-inspect').length,
        topRight: document.querySelectorAll('.maplibregl-ctrl-top-right .maplibregl-ctrl-inspect').length,
        theme: plugin.getTheme(map),
      };

      plugin.removeControl(map);
      plugin.removeControl(map);
      const removed = document.querySelectorAll('.maplibregl-ctrl-inspect').length;

      return { before, added, removed };
    });

    expect(result.before).toBe(0);
    expect(result.added.buttons).toBe(1);
    expect(result.added.topRight).toBe(1);
    expect(result.added.theme).toBe('system');
    expect(result.removed).toBe(0);
  });

  test('addControl honours position, showInspectButton and showInspectMap', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.inspect;
      const map = (window as any).__map;
      await plugin.initialize();

      plugin.addControl(map, { showInspectMap: true, showInspectButton: false }, 'bottom-left');

      const button = document.querySelector('.maplibregl-ctrl-inspect') as HTMLElement | null;
      const layout = {
        buttons: document.querySelectorAll('.maplibregl-ctrl-inspect').length,
        hidden: button?.closest('.maplibregl-ctrl-group') instanceof HTMLElement
          ? (button.closest('.maplibregl-ctrl-group') as HTMLElement).style.display
          : '',
        bottomLeftGroup: document.querySelectorAll('.maplibregl-ctrl-bottom-left .maplibregl-ctrl-group').length,
      };

      plugin.toggleInspector(map);
      const toggledOff = button?.className ?? '';
      plugin.toggleInspector(map);
      const toggledOn = button?.className ?? '';

      return { layout, toggledOff, toggledOn };
    });

    expect(result.layout.buttons).toBe(1);
    expect(result.layout.hidden).toBe('none');
    expect(result.layout.bottomLeftGroup).toBe(1);
    expect(result.toggledOff).toBe('maplibregl-ctrl-icon maplibregl-ctrl-inspect');
    expect(result.toggledOn).toBe('maplibregl-ctrl-icon maplibregl-ctrl-map');
  });

  test('the control button toggles the inspect style and notifies listeners', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.inspect;
      const map = (window as any).__map;
      await plugin.initialize();
      plugin.addControl(map);

      const calls: any[] = [];
      plugin.onToggle(map, {
        invokeMethodAsync: async (method: string, payload: string) => {
          calls.push(JSON.parse(payload));
        },
      });

      const hasFlag = () => Boolean(map.getStyle().metadata?.['maplibregl-inspect:inspect']);
      const waitForFlag = async (expected: boolean) => {
        for (let attempt = 0; attempt < 100; attempt += 1) {
          if (hasFlag() === expected) {
            return;
          }

          await new Promise(resolve => setTimeout(resolve, 20));
        }

        throw new Error(`inspect flag did not become ${expected}`);
      };

      const waitForLoaded = async () => {
        for (let attempt = 0; attempt < 100; attempt += 1) {
          if (map.isStyleLoaded()) {
            return;
          }

          await new Promise(resolve => setTimeout(resolve, 20));
        }

        throw new Error('style did not finish loading');
      };

      const button = document.querySelector('.maplibregl-ctrl-inspect') as HTMLButtonElement;
      button.click();
      await waitForFlag(true);
      await waitForLoaded();
      button.click();
      await waitForFlag(false);
      await waitForLoaded();
      await new Promise(resolve => setTimeout(resolve, 20));

      return { calls, flag: hasFlag() };
    });

    expect(result.calls).toEqual([
      { showInspectMap: true },
      { showInspectMap: false },
    ]);
    expect(result.flag).toBe(false);
  });

  test('theme changes are reflected in getTheme and the root attribute', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.inspect;
      const map = (window as any).__map;
      await plugin.initialize();
      plugin.addControl(map, { theme: 'dark' });

      const initial = {
        theme: plugin.getTheme(map),
        attribute: document.documentElement.getAttribute('data-inspect-theme'),
      };

      plugin.setTheme(map, 'light');
      const light = {
        theme: plugin.getTheme(map),
        attribute: document.documentElement.getAttribute('data-inspect-theme'),
      };

      plugin.setTheme(map, 'system');
      const system = {
        theme: plugin.getTheme(map),
        attribute: document.documentElement.getAttribute('data-inspect-theme'),
      };

      return { initial, light, system };
    });

    expect(result.initial).toEqual({ theme: 'dark', attribute: 'dark' });
    expect(result.light).toEqual({ theme: 'light', attribute: 'light' });
    expect(result.system).toEqual({ theme: 'system', attribute: null });
  });

  test('toggleInspector switches the inspect style and render rebuilds it', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.inspect;
      const map = (window as any).__map;
      await plugin.initialize();
      plugin.addControl(map);

      const hasFlag = () => Boolean(map.getStyle().metadata?.['maplibregl-inspect:inspect']);
      const waitForFlag = async (expected: boolean) => {
        for (let attempt = 0; attempt < 100; attempt += 1) {
          if (hasFlag() === expected) {
            return;
          }

          await new Promise(resolve => setTimeout(resolve, 20));
        }

        throw new Error(`inspect flag did not become ${expected}`);
      };

      const initialFlag = hasFlag();

      plugin.toggleInspector(map);
      await waitForFlag(true);
      const onFlag = hasFlag();

      plugin.render(map);

      plugin.toggleInspector(map);
      await waitForFlag(false);
      const offFlag = hasFlag();

      return { initialFlag, onFlag, offFlag };
    });

    expect(result.initialFlag).toBe(false);
    expect(result.onFlag).toBe(true);
    expect(result.offFlag).toBe(false);
  });

  test('toggle listeners receive each toggle, can be removed and are cleared with the control', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.inspect;
      const map = (window as any).__map;
      await plugin.initialize();
      plugin.addControl(map);

      const createReference = () => {
        const calls: any[] = [];
        return {
          calls,
          invokeMethodAsync: async (method: string, payload: string) => {
            calls.push({ method, payload: JSON.parse(payload) });
          },
        };
      };

      const first = createReference();
      const second = createReference();
      const firstId = plugin.onToggle(map, first);
      const secondId = plugin.onToggle(map, second);

      plugin.toggleInspector(map);
      plugin.toggleInspector(map);
      await new Promise(resolve => setTimeout(resolve, 20));

      const bothCalled = {
        first: first.calls.map(call => call.payload),
        second: second.calls.map(call => call.payload),
      };

      plugin.offListener(firstId);
      plugin.toggleInspector(map);
      await new Promise(resolve => setTimeout(resolve, 20));

      const afterOff = {
        first: first.calls.length,
        second: second.calls.length,
      };

      plugin.removeControl(map);
      plugin.addControl(map);
      plugin.toggleInspector(map);
      await new Promise(resolve => setTimeout(resolve, 20));

      const afterRemove = {
        second: second.calls.length,
        listenerExists: typeof secondId === 'string',
      };

      return { bothCalled, afterOff, afterRemove };
    });

    expect(result.bothCalled.first).toEqual([
      { showInspectMap: true },
      { showInspectMap: false },
    ]);
    expect(result.bothCalled.second).toEqual(result.bothCalled.first);
    expect(result.afterOff).toEqual({ first: 2, second: 3 });
    expect(result.afterRemove).toEqual({ second: 3, listenerExists: true });
  });

  test('toggle listeners are per map', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.inspect;
      const map = (window as any).__map;
      const map2 = (window as any).__map2;
      await plugin.initialize();

      plugin.addControl(map);
      plugin.addControl(map2);

      const calls: any[] = [];
      plugin.onToggle(map, {
        invokeMethodAsync: async (method: string, payload: string) => {
          calls.push(JSON.parse(payload));
        },
      });

      plugin.toggleInspector(map2);
      await new Promise(resolve => setTimeout(resolve, 20));
      const afterOtherMap = calls.length;

      plugin.toggleInspector(map);
      await new Promise(resolve => setTimeout(resolve, 20));

      return { afterOtherMap, afterOwnMap: calls.length, payload: calls[0] };
    });

    expect(result.afterOtherMap).toBe(0);
    expect(result.afterOwnMap).toBe(1);
    expect(result.payload).toEqual({ showInspectMap: true });
  });

  test('addControl replaces the control but keeps existing listeners', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.inspect;
      const map = (window as any).__map;
      await plugin.initialize();

      plugin.addControl(map);
      const calls: any[] = [];
      plugin.onToggle(map, {
        invokeMethodAsync: async (method: string, payload: string) => {
          calls.push(JSON.parse(payload));
        },
      });

      plugin.addControl(map, { theme: 'light' });
      const controls = document.querySelectorAll('.maplibregl-ctrl-inspect').length;
      plugin.toggleInspector(map);
      await new Promise(resolve => setTimeout(resolve, 20));

      return { controls, calls };
    });

    expect(result.controls).toBe(1);
    expect(result.calls).toEqual([{ showInspectMap: true }]);
  });

  test('members guard against a missing control and disposal is idempotent', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.inspect;
      const map = (window as any).__map;
      await plugin.initialize();

      const errors: string[] = [];
      for (const action of [
        () => plugin.toggleInspector(map),
        () => plugin.setTheme(map, 'dark'),
        () => plugin.getTheme(map),
        () => plugin.render(map),
      ]) {
        try {
          action();
          errors.push('no-error');
        } catch (error) {
          errors.push(String(error));
        }
      }

      plugin.removeControl(map);
      plugin.dispose(map);
      plugin.dispose(map);

      plugin.addControl(map);
      const reattached = document.querySelectorAll('.maplibregl-ctrl-inspect').length;

      return { errors, reattached };
    });

    expect(result.errors).toHaveLength(4);
    expect(result.errors.every(error => error.includes('Inspect control is not added'))).toBe(true);
    expect(result.reattached).toBe(1);
  });
});
