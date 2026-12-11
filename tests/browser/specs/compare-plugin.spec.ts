import { expect, test } from '@playwright/test';

test.describe('Compare plugin', () => {
  test.beforeEach(async ({ page }) => {
    await page.goto('/plugins.html');
    await page.waitForFunction(() => (window as any).__ready || (window as any).__error);
    expect(await page.evaluate(() => (window as any).__error ?? null)).toBeNull();
  });

  test('initialize loads the compare bundle and stylesheets, and mapsReady reports both maps', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.compare;
      await Promise.all([plugin.initialize(), plugin.initialize()]);
      await plugin.initialize();

      return {
        compare: typeof (globalThis as any).maplibregl?.Compare,
        ready: plugin.mapsReady('map', 'map2'),
        missingBefore: plugin.mapsReady('missing', 'map2'),
        missingAfter: plugin.mapsReady('map', 'missing'),
        links: Array.from(document.querySelectorAll('link[data-maplibre-asset]'))
          .map((link: any) => link.dataset.maplibreAsset)
          .filter((id: string) => id === 'maplibre-gl-compare' || id === 'blazor-compare-plugin')
          .sort(),
      };
    });

    expect(result.compare).toBe('function');
    expect(result.ready).toBe(true);
    expect(result.missingBefore).toBe(false);
    expect(result.missingAfter).toBe(false);
    expect(result.links).toEqual(['blazor-compare-plugin', 'maplibre-gl-compare']);
  });

  test('createCompare builds the default vertical slider and exposes its state', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.compare;
      await plugin.initialize();

      const initialPosition = await plugin.createCompare('map', 'map2', 'default', '#cmp', {
        mousemove: false,
        orientation: 'vertical',
      });

      const state = plugin.getSliderState('map', 'default');

      return {
        initialPosition,
        state,
        current: plugin.getCurrentPosition('map', 'default'),
        container: document.querySelectorAll('.maplibregl-compare').length,
        verticalSwiper: document.querySelectorAll('.compare-swiper-vertical').length,
        styled: document.querySelector('#cmp')?.classList.contains('blazor-maplibre-compare'),
      };
    });

    expect(result.initialPosition).toBeGreaterThan(0);
    expect(result.current).toBeCloseTo(result.initialPosition, 0);
    expect(result.state.position).toBeCloseTo(result.initialPosition, 0);
    expect(result.state.width).toBeGreaterThan(0);
    expect(result.state.height).toBeGreaterThan(0);
    expect(result.state.ratio).toBeGreaterThan(0);
    expect(result.state.ratio).toBeLessThan(1);
    expect(result.container).toBe(1);
    expect(result.verticalSwiper).toBe(1);
    expect(result.styled).toBe(true);
  });

  test('createCompare honours horizontal orientation and handle styling', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.compare;
      await plugin.initialize();

      await plugin.createCompare('map', 'map2', 'horizontal', '#cmp', {
        orientation: 'horizontal',
        handle: {
          cssClass: 'spec-handle',
          size: 44,
          backgroundColor: '#112233',
          borderColor: '#445566',
          borderWidth: 3,
          borderRadius: '50%',
          boxShadow: '0 0 4px #000',
          lineColor: '#778899',
          lineWidth: 2,
          icon: 'grip',
        },
      });

      const container = document.querySelector('#cmp') as HTMLElement;
      const swiper = container.querySelector('.compare-swiper-horizontal') as HTMLElement;
      return {
        horizontal: Boolean(swiper),
        classes: container.className,
        style: {
          size: container.style.getPropertyValue('--blazor-compare-handle-size'),
          background: container.style.getPropertyValue('--blazor-compare-handle-bg'),
          borderColor: container.style.getPropertyValue('--blazor-compare-handle-border-color'),
          borderWidth: container.style.getPropertyValue('--blazor-compare-handle-border-width'),
          radius: container.style.getPropertyValue('--blazor-compare-handle-radius'),
          shadow: container.style.getPropertyValue('--blazor-compare-handle-shadow'),
          lineColor: container.style.getPropertyValue('--blazor-compare-line-color'),
          lineWidth: container.style.getPropertyValue('--blazor-compare-line-width'),
        },
        iconClass: swiper.querySelector('.blazor-compare-handle-icon')?.className,
        iconSvg: Boolean(swiper.querySelector('.blazor-compare-handle-icon svg')),
      };
    });

    expect(result.horizontal).toBe(true);
    expect(result.classes).toContain('spec-handle');
    expect(result.style).toEqual({
      size: '44px',
      background: '#112233',
      borderColor: '#445566',
      borderWidth: '3px',
      radius: '50%',
      shadow: '0 0 4px #000',
      lineColor: '#778899',
      lineWidth: '2px',
    });
    expect(result.iconClass).toBe('blazor-compare-handle-icon');
    expect(result.iconSvg).toBe(true);
  });

  test('customIconHtml is sanitized before insertion', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.compare;
      await plugin.initialize();

      await plugin.createCompare('map', 'map2', 'icon', '#cmp', {
        handle: {
          customIconHtml: '<span id="safe-icon" onclick="alert(1)" style="color: red">X</span><script>alert(2)</script>',
        },
      });

      const swiper = document.querySelector('.compare-swiper-vertical') as HTMLElement;
      const safe = swiper.querySelector('#safe-icon') as HTMLElement | null;
      return {
        text: safe?.textContent,
        onclick: safe?.getAttribute('onclick'),
        scripts: swiper.querySelectorAll('script').length,
      };
    });

    expect(result.text).toBe('X');
    expect(result.onclick).toBeNull();
    expect(result.scripts).toBe(0);
  });

  test('setSlider updates position and unknown instances return neutral state', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.compare;
      await plugin.initialize();
      await plugin.createCompare('map', 'map2', 'slider', '#cmp');

      plugin.setSlider('map', 'slider', 240);
      const known = {
        position: plugin.getCurrentPosition('map', 'slider'),
        state: plugin.getSliderState('map', 'slider'),
      };

      plugin.setSlider('map', 'missing', 50);
      const missing = {
        position: plugin.getCurrentPosition('map', 'missing'),
        state: plugin.getSliderState('map', 'missing'),
      };

      return { known, missing };
    });

    expect(result.known.position).toBeCloseTo(240, 0);
    expect(result.known.state.position).toBeCloseTo(240, 0);
    expect(result.missing.position).toBe(0);
    expect(result.missing.state).toEqual({ position: 0, width: 0, height: 0, ratio: 0.5 });
  });

  test('slideend listeners can be registered before create, fire on mouseup and be removed', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.compare;
      await plugin.initialize();

      const calls: any[] = [];
      const listenerId = plugin.onSlideEnd('map', 'slide', {
        invokeMethodAsync: async (method: string, payload: string) => {
          calls.push(JSON.parse(payload));
        },
      });

      await plugin.createCompare('map', 'map2', 'slide', '#cmp');

      const swiper = document.querySelector('.compare-swiper-vertical') as HTMLElement;
      swiper.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, clientX: 100, clientY: 100 }));
      document.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, clientX: 220, clientY: 100 }));
      await new Promise(resolve => setTimeout(resolve, 30));

      const fired = calls.slice();
      plugin.off('map', listenerId);
      swiper.dispatchEvent(new MouseEvent('mousedown', { bubbles: true, clientX: 100, clientY: 100 }));
      document.dispatchEvent(new MouseEvent('mouseup', { bubbles: true, clientX: 260, clientY: 100 }));
      await new Promise(resolve => setTimeout(resolve, 30));

      return { listenerId, fired, afterOff: calls.length };
    });

    expect(result.listenerId).toBe('slide:1');
    expect(result.fired).toHaveLength(1);
    expect(result.fired[0].currentPosition).toBeGreaterThan(0);
    expect(result.afterOff).toBe(1);
  });

  test('remove and dispose are idempotent and re-create cleanly', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.compare;
      await plugin.initialize();

      const calls: any[] = [];
      plugin.onSlideEnd('map', 'lifecycle', {
        invokeMethodAsync: async (method: string, payload: string) => {
          calls.push(JSON.parse(payload));
        },
      });

      await plugin.createCompare('map', 'map2', 'lifecycle', '#cmp');
      plugin.remove('map', 'lifecycle');
      plugin.remove('map', 'lifecycle');
      const afterRemove = {
        controls: document.querySelectorAll('.maplibregl-compare').length,
        containerStyled: document.querySelector('#cmp > .maplibregl-compare') !== null,
      };

      await plugin.createCompare('map', 'map2', 'lifecycle', '#cmp');
      const recreated = document.querySelectorAll('.maplibregl-compare').length;

      plugin.dispose('map', 'lifecycle');
      plugin.dispose('map', 'lifecycle');

      return {
        afterRemove,
        recreated,
        afterDispose: document.querySelectorAll('.maplibregl-compare').length,
        listenersAfterDispose: calls.length,
        stateAfterDispose: plugin.getSliderState('map', 'lifecycle'),
      };
    });

    expect(result.afterRemove.controls).toBe(0);
    expect(result.afterRemove.containerStyled).toBe(false);
    expect(result.recreated).toBe(1);
    expect(result.afterDispose).toBe(0);
    expect(result.listenersAfterDispose).toBe(0);
    expect(result.stateAfterDispose).toEqual({ position: 0, width: 0, height: 0, ratio: 0.5 });
  });

  test('createCompare rejects unknown maps and containers', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.compare;
      await plugin.initialize();

      const capture = async (action: () => Promise<number>) => {
        try {
          await action();
          return 'no-error';
        } catch (error) {
          return String(error);
        }
      };

      return {
        missingMap: await capture(() => plugin.createCompare('missing', 'map2', 'x', '#cmp')),
        missingAfter: await capture(() => plugin.createCompare('map', 'missing', 'x', '#cmp')),
        missingContainer: await capture(() => plugin.createCompare('map', 'map2', 'x', '#missing-container')),
        offUnknown: (() => {
          try {
            plugin.off('map', 'missing:1');
            return 'ok';
          } catch (error) {
            return String(error);
          }
        })(),
      };
    });

    expect(result.missingMap).toContain('Map "missing" was not found');
    expect(result.missingAfter).toContain('Map "missing" was not found');
    expect(result.missingContainer).toContain('Compare container "#missing-container" was not found');
    expect(result.offUnknown).toBe('ok');
  });
});
