import { expect, test } from '@playwright/test';

// End-to-end coverage for the Directions plugin module against the real MapLibre bundle.
// Routing calls are intercepted and answered with a deterministic OSRM-compatible response.

type OsrmRequest = { url: string; method: string; body: string | null };

function parseCoordinates(url: string, body: string | null): [number, number][] {
  const value = body
    ? new URLSearchParams(body).get('coordinates')
    : new URL(url).pathname.split('/').pop();

  return (value ?? '')
    .split(';')
    .filter(Boolean)
    .map(pair => {
      const [lng, lat] = pair.split(',').map(Number);
      return [lng, lat] as [number, number];
    });
}

function osrmResponse(coordinates: [number, number][]) {
  return {
    code: 'Ok',
    routes: [
      {
        geometry: { type: 'LineString', coordinates },
        legs: [{}],
      },
    ],
    waypoints: coordinates.map(location => ({ location })),
  };
}

async function mockOsrm(page: any, options: { delayMs?: number } = {}) {
  const requests: OsrmRequest[] = [];

  await page.route('**/route/v1/**', async (route: any) => {
    const request = route.request();
    const record = {
      url: request.url(),
      method: request.method(),
      body: request.postData(),
    };
    requests.push(record);

    if (options.delayMs) {
      await new Promise(resolve => setTimeout(resolve, options.delayMs));
    }

    const coordinates = parseCoordinates(record.url, record.body);
    await route
      .fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(osrmResponse(coordinates)),
      })
      .catch(() => {});
  });

  return requests;
}

const routeOptions = { requestOptions: { geometries: 'geojson', overview: 'full' } };

test.describe('Directions plugin', () => {
  test.beforeEach(async ({ page }) => {
    await page.goto('/plugins.html');
    await page.waitForFunction(() => (window as any).__ready || (window as any).__error);
    expect(await page.evaluate(() => (window as any).__error ?? null)).toBeNull();
  });

  test('attach creates the source, default layers and all default state', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.directions;
      const map = (window as any).__map;
      await plugin.initialize(map);

      plugin.attach(map);

      return {
        sourceType: map.getSource('maplibre-gl-directions').serialize().type,
        featureCount: map.getSource('maplibre-gl-directions').serialize().data.features.length,
        layers: [
          'maplibre-gl-directions-waypoint',
          'maplibre-gl-directions-waypoint-casing',
          'maplibre-gl-directions-snappoint',
          'maplibre-gl-directions-snappoint-casing',
          'maplibre-gl-directions-routeline',
          'maplibre-gl-directions-routeline-casing',
          'maplibre-gl-directions-alt-routeline',
          'maplibre-gl-directions-alt-routeline-casing',
        ].filter(id => Boolean(map.getLayer(id))),
        interactive: plugin.getInteractive(map),
        hoverable: plugin.getHoverable(map),
        allowRouteSwitch: plugin.getAllowRouteSwitch(map),
        waypoints: plugin.getWaypoints(map),
        bearings: plugin.getWaypointsBearings(map),
      };
    });

    expect(result.sourceType).toBe('geojson');
    expect(result.featureCount).toBe(0);
    expect(result.layers).toHaveLength(8);
    expect(result.interactive).toBe(false);
    expect(result.hoverable).toBe(false);
    expect(result.allowRouteSwitch).toBe(false);
    expect(result.waypoints).toEqual([]);
    expect(result.bearings).toEqual([]);
  });

  test('setWaypoints requests the mocked provider and returns the waypoints in order', async ({ page }) => {
    const requests = await mockOsrm(page);

    const result = await page.evaluate(async (options) => {
      const plugin = (window as any).__plugins.directions;
      const map = (window as any).__map;
      await plugin.initialize(map);
      plugin.attach(map, options);

      await plugin.setWaypoints(map, [
        { lng: 37.6, lat: 55.7 },
        { lng: 37.7, lat: 55.8 },
      ]);

      const data = map.getSource('maplibre-gl-directions').serialize().data;
      return {
        waypoints: plugin.getWaypoints(map),
        featureTypes: Array.from(new Set(
          data.features.map((feature: any) => feature.properties?.type).filter(Boolean),
        )).sort(),
        routeFeatures: data.features.filter((feature: any) => Boolean(feature.properties?.route)).length,
        featureCount: data.features.length,
      };
    }, routeOptions);

    expect(result.waypoints).toEqual([
      { lng: 37.6, lat: 55.7 },
      { lng: 37.7, lat: 55.8 },
    ]);
    expect(result.featureCount).toBeGreaterThan(2);
    expect(result.featureTypes).toEqual(expect.arrayContaining(['WAYPOINT', 'SNAPPOINT', 'SNAPLINE']));
    expect(result.routeFeatures).toBeGreaterThan(0);

    expect(requests).toHaveLength(1);
    expect(requests[0].method).toBe('GET');
    expect(requests[0].url).toContain('37.6,55.7;37.7,55.8');
    expect(requests[0].url).toContain('geometries=geojson');
    expect(requests[0].url).toContain('overview=full');
  });

  test('addWaypoint keeps the requested index and removeWaypoint re-fetches', async ({ page }) => {
    const requests = await mockOsrm(page);

    const result = await page.evaluate(async (options) => {
      const plugin = (window as any).__plugins.directions;
      const map = (window as any).__map;
      await plugin.initialize(map);
      plugin.attach(map, options);
      await plugin.setWaypoints(map, [
        { lng: 37.6, lat: 55.7 },
        { lng: 37.8, lat: 55.9 },
      ]);

      await plugin.addWaypoint(map, { lng: 37.7, lat: 55.8 }, 1);
      const afterAdd = plugin.getWaypoints(map);

      await plugin.removeWaypoint(map, 0);
      const afterRemove = plugin.getWaypoints(map);

      return { afterAdd, afterRemove };
    }, routeOptions);

    expect(result.afterAdd).toEqual([
      { lng: 37.6, lat: 55.7 },
      { lng: 37.7, lat: 55.8 },
      { lng: 37.8, lat: 55.9 },
    ]);
    expect(result.afterRemove).toEqual([
      { lng: 37.7, lat: 55.8 },
      { lng: 37.8, lat: 55.9 },
    ]);
    expect(requests).toHaveLength(3);
    expect(requests[1].url).toContain('37.6,55.7;37.7,55.8;37.8,55.9');
    expect(requests[2].url).toContain('37.7,55.8;37.8,55.9');
  });

  test('setWaypoints accepts per-leg profiles and issues one request per profile group', async ({ page }) => {
    const requests = await mockOsrm(page);

    const result = await page.evaluate(async (options) => {
      const plugin = (window as any).__plugins.directions;
      const map = (window as any).__map;
      await plugin.initialize(map);
      plugin.attach(map, options);

      await plugin.setWaypoints(
        map,
        [
          { lng: 1, lat: 1 },
          { lng: 2, lat: 2 },
          { lng: 3, lat: 3 },
        ],
        ['walking', 'cycling'],
      );

      return plugin.getWaypoints(map);
    }, routeOptions);

    expect(result.length).toBeGreaterThanOrEqual(3);
    expect(result[0]).toEqual({ lng: 1, lat: 1 });
    expect(result[result.length - 1]).toEqual({ lng: 3, lat: 3 });
    expect(requests).toHaveLength(2);
    expect(requests[0].url).toContain('/walking/1,1;2,2');
    expect(requests[1].url).toContain('/cycling/2,2;3,3');
  });

  test('interactive, hoverable and allowRouteSwitch are independent booleans', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.directions;
      const map = (window as any).__map;
      await plugin.initialize(map);
      plugin.attach(map);

      const initial = {
        interactive: plugin.getInteractive(map),
        hoverable: plugin.getHoverable(map),
        allowRouteSwitch: plugin.getAllowRouteSwitch(map),
      };

      plugin.setInteractive(map, true);
      plugin.setHoverable(map, true);
      plugin.setAllowRouteSwitch(map, true);
      const enabled = {
        interactive: plugin.getInteractive(map),
        hoverable: plugin.getHoverable(map),
        allowRouteSwitch: plugin.getAllowRouteSwitch(map),
      };

      plugin.setInteractive(map, false);
      plugin.setHoverable(map, false);
      plugin.setAllowRouteSwitch(map, false);
      const disabled = {
        interactive: plugin.getInteractive(map),
        hoverable: plugin.getHoverable(map),
        allowRouteSwitch: plugin.getAllowRouteSwitch(map),
      };

      return { initial, enabled, disabled };
    });

    expect(result.initial).toEqual({ interactive: false, hoverable: false, allowRouteSwitch: false });
    expect(result.enabled).toEqual({ interactive: true, hoverable: true, allowRouteSwitch: true });
    expect(result.disabled).toEqual({ interactive: false, hoverable: false, allowRouteSwitch: false });
  });

  test('interactive map clicks add waypoints and fetch the route', async ({ page }) => {
    const requests = await mockOsrm(page);

    const result = await page.evaluate(async (options) => {
      const plugin = (window as any).__plugins.directions;
      const map = (window as any).__map;
      await plugin.initialize(map);
      plugin.attach(map, options);
      plugin.setInteractive(map, true);

      const clickAt = (lng: number, lat: number) =>
        map.fire('click', {
          point: map.project([lng, lat]),
          lngLat: { lng, lat },
        });

      clickAt(10, 10);
      clickAt(20, 20);

      for (let attempt = 0; attempt < 100; attempt += 1) {
        if (plugin.getWaypoints(map).length >= 2) {
          break;
        }

        await new Promise(resolve => setTimeout(resolve, 20));
      }

      await new Promise(resolve => setTimeout(resolve, 120));

      return {
        waypoints: plugin.getWaypoints(map),
        features: map.getSource('maplibre-gl-directions').serialize().data.features.length,
      };
    }, routeOptions);

    expect(result.waypoints).toEqual([
      { lng: 10, lat: 10 },
      { lng: 20, lat: 20 },
    ]);
    expect(result.features).toBeGreaterThan(0);
    expect(requests.length).toBeGreaterThanOrEqual(1);
    expect(requests[0].url).toContain('10,10;20,20');
  });

  test('bearings are read back when enabled and ignored when disabled', async ({ page }) => {
    const requests = await mockOsrm(page);

    const result = await page.evaluate(async (options) => {
      const plugin = (window as any).__plugins.directions;
      const map = (window as any).__map;
      await plugin.initialize(map);

      plugin.attach(map, { ...options, bearings: true });
      await plugin.setWaypoints(map, [
        { lng: 37.6, lat: 55.7 },
        { lng: 37.7, lat: 55.8 },
      ]);
      plugin.setWaypointsBearings(map, [
        { bearing: 90, tolerance: 15 },
        null,
      ]);
      const enabled = plugin.getWaypointsBearings(map);

      plugin.attach(map, { ...options, bearings: false });
      await plugin.setWaypoints(map, [
        { lng: 1, lat: 1 },
        { lng: 2, lat: 2 },
      ]);
      plugin.setWaypointsBearings(map, [{ bearing: 45, tolerance: 10 }, null]);
      const disabled = plugin.getWaypointsBearings(map);

      return { enabled, disabled };
    }, routeOptions);

    expect(result.enabled).toEqual([
      { bearing: 90, tolerance: 15 },
      null,
    ]);
    expect(result.disabled).toEqual([]);
    expect(requests.length).toBeGreaterThanOrEqual(2);
    expect(requests.some(request => request.url.includes('bearings='))).toBe(true);
  });

  test('clear removes every drawn feature but keeps the instance usable', async ({ page }) => {
    await mockOsrm(page);

    const result = await page.evaluate(async (options) => {
      const plugin = (window as any).__plugins.directions;
      const map = (window as any).__map;
      await plugin.initialize(map);
      plugin.attach(map, options);
      await plugin.setWaypoints(map, [
        { lng: 37.6, lat: 55.7 },
        { lng: 37.7, lat: 55.8 },
      ]);

      const before = map.getSource('maplibre-gl-directions').serialize().data.features.length;
      plugin.clear(map);
      const after = map.getSource('maplibre-gl-directions').serialize().data.features.length;
      const waypoints = plugin.getWaypoints(map);

      plugin.clear(map);
      return { before, after, waypoints };
    }, routeOptions);

    expect(result.before).toBeGreaterThan(0);
    expect(result.after).toBe(0);
    expect(result.waypoints).toEqual([]);
  });

  test('loading indicator can be added, replaced and removed', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.directions;
      const map = (window as any).__map;
      await plugin.initialize(map);
      plugin.attach(map);

      const count = () =>
        document.querySelectorAll('.maplibregl-ctrl-top-left > *').length;

      const before = count();
      plugin.addLoadingIndicator(map, 'top-left');
      const added = count();
      plugin.addLoadingIndicator(map, 'top-left');
      const replaced = count();
      plugin.removeLoadingIndicator(map);
      const removed = count();
      plugin.removeLoadingIndicator(map);

      return { before, added, replaced, removed };
    });

    expect(result.before).toBe(0);
    expect(result.added).toBe(1);
    expect(result.replaced).toBe(1);
    expect(result.removed).toBe(0);
  });

  test('events carry payloads for waypoints, routes and bearings', async ({ page }) => {
    await mockOsrm(page);

    const result = await page.evaluate(async (options) => {
      const plugin = (window as any).__plugins.directions;
      const map = (window as any).__map;
      await plugin.initialize(map);
      plugin.attach(map, { ...options, bearings: true });

      const calls: any[] = [];
      const reference = {
        invokeMethodAsync: async (method: string, payload: string) => {
          calls.push({ method, payload: JSON.parse(payload) });
        },
      };

      const ids = {
        start: plugin.onEvent(map, 'fetchroutesstart', reference),
        end: plugin.onEvent(map, 'fetchroutesend', reference),
        set: plugin.onEvent(map, 'setwaypoints', reference),
        beforeAdd: plugin.onEvent(map, 'beforeaddwaypoint', reference),
        add: plugin.onEvent(map, 'addwaypoint', reference),
        beforeRemove: plugin.onEvent(map, 'beforeremovewaypoint', reference),
        remove: plugin.onEvent(map, 'removewaypoint', reference),
        rotate: plugin.onEvent(map, 'rotatewaypoints', reference),
      };

      await plugin.setWaypoints(map, [
        { lng: 37.6, lat: 55.7 },
        { lng: 37.7, lat: 55.8 },
      ]);
      await plugin.addWaypoint(map, { lng: 37.65, lat: 55.75 }, 1);
      await plugin.removeWaypoint(map, 0);
      plugin.setWaypointsBearings(map, [{ bearing: 90, tolerance: 15 }, null, null]);
      await new Promise(resolve => setTimeout(resolve, 40));

      const byType = (type: string) =>
        calls.map(call => call.payload).filter(payload => payload.type === type);

      const snapshot = {
        start: byType('fetchroutesstart').length,
        end: byType('fetchroutesend')[0],
        set: byType('setwaypoints')[0],
        beforeAdd: byType('beforeaddwaypoint')[0],
        add: byType('addwaypoint')[0],
        beforeRemove: byType('beforeremovewaypoint')[0],
        remove: byType('removewaypoint')[0],
        rotate: byType('rotatewaypoints').length,
      };

      plugin.offListener(ids.add);
      await plugin.addWaypoint(map, { lng: 1, lat: 1 });
      await new Promise(resolve => setTimeout(resolve, 20));
      const afterOff = byType('addwaypoint').length;

      return { snapshot, ids, afterOff, total: calls.length };
    }, routeOptions);

    expect(result.snapshot.start).toBeGreaterThan(0);
    expect(result.snapshot.end.type).toBe('fetchroutesend');
    expect(result.snapshot.end.directions.code).toBe('Ok');
    expect(result.snapshot.set).toEqual({ type: 'setwaypoints', defaultPrevented: false });
    expect(result.snapshot.beforeAdd).toMatchObject({
      type: 'beforeaddwaypoint',
      index: 1,
      coordinates: { lng: 37.65, lat: 55.75 },
    });
    expect(result.snapshot.add).toMatchObject({
      type: 'addwaypoint',
      index: 1,
      coordinates: { lng: 37.65, lat: 55.75 },
    });
    expect(result.snapshot.beforeRemove).toMatchObject({ type: 'beforeremovewaypoint', index: 0 });
    expect(result.snapshot.remove).toMatchObject({ type: 'removewaypoint', index: 0 });
    expect(result.snapshot.rotate).toBeGreaterThan(0);
    expect(result.afterOff).toBe(1);
    expect(result.total).toBeGreaterThan(0);
  });

  test('detach removes layers and listeners; dispose and reattach stay isolated per map', async ({ page }) => {
    await mockOsrm(page);

    const result = await page.evaluate(async (options) => {
      const plugin = (window as any).__plugins.directions;
      const map = (window as any).__map;
      const map2 = (window as any).__map2;
      await plugin.initialize(map);
      await plugin.initialize(map2);

      plugin.attach(map, options);
      plugin.attach(map2, options);

      const calls: any[] = [];
      plugin.onEvent(map, 'fetchroutesend', {
        invokeMethodAsync: async (method: string, payload: string) => {
          calls.push(JSON.parse(payload));
        },
      });

      plugin.detach(map);
      const detached = {
        source: Boolean(map.getSource('maplibre-gl-directions')),
        layers: ['maplibre-gl-directions-waypoint', 'maplibre-gl-directions-routeline']
          .filter(id => Boolean(map.getLayer(id))),
        otherMap: Boolean(map2.getSource('maplibre-gl-directions')),
      };

      plugin.attach(map, options);
      await plugin.setWaypoints(map, [
        { lng: 1, lat: 1 },
        { lng: 2, lat: 2 },
      ]);
      await new Promise(resolve => setTimeout(resolve, 20));
      const afterReattach = calls.length;

      plugin.dispose(map2);
      plugin.dispose(map2);

      return {
        detached,
        afterReattach,
        secondDetached: !map2.getSource('maplibre-gl-directions'),
        firstAttached: Boolean(map.getSource('maplibre-gl-directions')),
      };
    }, routeOptions);

    expect(result.detached).toEqual({ source: false, layers: [], otherMap: true });
    expect(result.afterReattach).toBe(0);
    expect(result.secondDetached).toBe(true);
    expect(result.firstAttached).toBe(true);
  });

  test('guards every member before attach and remains usable after dispose', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.directions;
      const map = (window as any).__map;
      await plugin.initialize(map);

      const errors: string[] = [];
      for (const action of [
        () => plugin.getWaypoints(map),
        () => plugin.setWaypoints(map, []),
        () => plugin.addWaypoint(map, { lng: 0, lat: 0 }),
        () => plugin.removeWaypoint(map, 0),
        () => plugin.clear(map),
        () => plugin.abort(map),
        () => plugin.addLoadingIndicator(map),
        () => plugin.onEvent(map, 'fetchroutesstart', { invokeMethodAsync: async () => {} }),
        () => plugin.setInteractive(map, true),
      ]) {
        try {
          const value = action();
          if (value && typeof value.catch === 'function') {
            await value;
          }
          errors.push('no-error');
        } catch (error) {
          errors.push(String(error));
        }
      }

      plugin.detach(map);
      plugin.dispose(map);
      plugin.dispose(map);
      plugin.attach(map);
      const reattached = Boolean(map.getSource('maplibre-gl-directions'));

      return { errors, reattached };
    });

    expect(result.errors).toHaveLength(9);
    expect(result.errors.every(error => error.includes('not attached'))).toBe(true);
    expect(result.reattached).toBe(true);
  });

  test('custom sourceName and custom layers are applied', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.directions;
      const map = (window as any).__map;
      await plugin.initialize(map);

      plugin.attach(map, { sourceName: 'custom-directions' });
      const customSource = {
        source: Boolean(map.getSource('custom-directions')),
        defaultSource: Boolean(map.getSource('maplibre-gl-directions')),
        waypointLayer: Boolean(map.getLayer('custom-directions-waypoint')),
      };
      plugin.detach(map);

      plugin.attach(map, {
        layers: [{ id: 'custom-dot', type: 'circle', source: 'maplibre-gl-directions' }],
      });
      const customLayers = {
        custom: Boolean(map.getLayer('custom-dot')),
        defaultWaypoint: Boolean(map.getLayer('maplibre-gl-directions-waypoint')),
      };

      return { customSource, customLayers };
    });

    expect(result.customSource).toEqual({
      source: true,
      defaultSource: false,
      waypointLayer: true,
    });
    expect(result.customLayers).toEqual({ custom: true, defaultWaypoint: false });
  });

  test('makePostRequest sends the payload as POST form data', async ({ page }) => {
    const requests = await mockOsrm(page);

    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.directions;
      const map = (window as any).__map;
      await plugin.initialize(map);
      plugin.attach(map, {
        makePostRequest: true,
        requestOptions: {
          access_token: 'test-token',
          geometries: 'geojson',
          overview: 'full',
        },
      });

      await plugin.setWaypoints(map, [
        { lng: 37.6, lat: 55.7 },
        { lng: 37.7, lat: 55.8 },
      ]);

      return plugin.getWaypoints(map);
    });

    expect(result).toHaveLength(2);
    expect(requests).toHaveLength(1);
    expect(requests[0].method).toBe('POST');
    expect(requests[0].url).toContain('access_token=test-token');
    expect(requests[0].body).toContain('coordinates=37.6%2C55.7%3B37.7%2C55.8');
    expect(requests[0].body).toContain('geometries=geojson');
  });

  test('abort cancels an in-flight request', async ({ page }) => {
    const requests = await mockOsrm(page, { delayMs: 600 });

    await page.evaluate(async (options) => {
      const plugin = (window as any).__plugins.directions;
      const map = (window as any).__map;
      await plugin.initialize(map);
      plugin.attach(map, options);

      const events: any[] = [];
      plugin.onEvent(map, 'fetchroutesend', {
        invokeMethodAsync: async (method: string, payload: string) => {
          events.push(JSON.parse(payload));
        },
      });

      (window as any).__abortEvents = events;
      (window as any).__abortStarted = performance.now();
      (window as any).__abortOutcome = plugin
        .setWaypoints(map, [
          { lng: 1, lat: 1 },
          { lng: 2, lat: 2 },
        ])
        .then(() => {
          (window as any).__abortElapsed = performance.now() - (window as any).__abortStarted;
          return 'resolved';
        }, (error: any) => `rejected:${error.name}`);
    }, routeOptions);

    await expect.poll(() => requests.length).toBeGreaterThan(0);
    await page.evaluate(() => (window as any).__plugins.directions.abort((window as any).__map));
    const outcome = await page.evaluate(() => (window as any).__abortOutcome);
    await page.evaluate(() => new Promise(resolve => setTimeout(resolve, 30)));
    const captured = await page.evaluate(() => ({
      events: (window as any).__abortEvents,
      elapsed: (window as any).__abortElapsed,
    }));

    expect(outcome).toBe('resolved');
    expect(captured.elapsed).toBeLessThan(500);
    expect(captured.events).toHaveLength(1);
    expect(captured.events[0].type).toBe('fetchroutesend');
    expect(captured.events[0].directions).toBeUndefined();
  });

  test('requestTimeout aborts a stalled request', async ({ page }) => {
    await mockOsrm(page, { delayMs: 600 });

    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.directions;
      const map = (window as any).__map;
      await plugin.initialize(map);
      plugin.attach(map, {
        requestTimeout: 60,
        requestOptions: { geometries: 'geojson' },
      });

      const events: any[] = [];
      plugin.onEvent(map, 'fetchroutesend', {
        invokeMethodAsync: async (method: string, payload: string) => {
          events.push(JSON.parse(payload));
        },
      });

      const started = performance.now();
      const outcome = await plugin
        .setWaypoints(map, [
          { lng: 1, lat: 1 },
          { lng: 2, lat: 2 },
        ])
        .then(() => 'resolved', (error: any) => `rejected:${error.name}`);
      await new Promise(resolve => setTimeout(resolve, 30));

      return {
        outcome,
        elapsed: performance.now() - started,
        events,
      };
    });

    expect(result.outcome).toBe('resolved');
    expect(result.elapsed).toBeLessThan(500);
    expect(result.events).toHaveLength(1);
    expect(result.events[0].type).toBe('fetchroutesend');
    expect(result.events[0].directions).toBeUndefined();
  });
});
