import { expect, test } from '@playwright/test';

const pointFeature = {
  type: 'Feature',
  properties: { mode: 'point' },
  geometry: { type: 'Point', coordinates: [0, 0] },
};

const secondPointFeature = {
  type: 'Feature',
  properties: { mode: 'point' },
  geometry: { type: 'Point', coordinates: [10, 10] },
};

const polygonFeature = {
  type: 'Feature',
  properties: { mode: 'polygon' },
  geometry: {
    type: 'Polygon',
    coordinates: [[[0, 0], [1, 0], [1, 1], [0, 0]]],
  },
};

test.describe('TerraDraw plugin', () => {
  test.beforeEach(async ({ page }) => {
    await page.goto('/plugins.html');
    await page.waitForFunction(() => (window as any).__ready || (window as any).__error);
    expect(await page.evaluate(() => (window as any).__error ?? null)).toBeNull();
  });

  test('addControl supports draw, measure and valhalla controls with explicit ids', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.terradraw;
      const map = (window as any).__map;
      await plugin.initialize(map);

      const drawId = await plugin.addControl(
        map,
        'draw',
        { modes: ['point', 'polygon', 'select', 'delete'], open: true },
        'top-left',
        'draw-1',
      );
      const measureId = await plugin.addControl(map, 'measure', {}, 'top-right', 'measure-1');
      const valhallaId = await plugin.addControl(
        map,
        'valhalla',
        {
          modes: ['routing', 'time-isochrone', 'distance-isochrone'],
          valhallaOptions: { url: 'https://valhalla.example.test/route' },
        },
        'top-right',
        'valhalla-1',
      );

      return {
        drawId,
        measureId,
        valhallaId,
        ids: plugin.getControlIds(map),
        active: plugin.getActiveControlId(map),
        types: [
          plugin.getControlType(map, 'draw-1'),
          plugin.getControlType(map, 'measure-1'),
          plugin.getControlType(map, 'valhalla-1'),
        ],
        snapshot: plugin.getSnapshot(map, 'draw-1'),
      };
    });

    expect(result.drawId).toBe('draw-1');
    expect(result.measureId).toBe('measure-1');
    expect(result.valhallaId).toBe('valhalla-1');
    expect(result.ids).toEqual(['draw-1', 'measure-1', 'valhalla-1']);
    expect(result.active).toBe('valhalla-1');
    expect(result.types).toEqual(['draw', 'measure', 'valhalla']);
    expect(result.snapshot).toEqual([]);
  });

  test('addControl replaces a control with the same id', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.terradraw;
      const map = (window as any).__map;
      await plugin.initialize(map);

      await plugin.addControl(map, 'draw', {}, 'top-left', 'same');
      await plugin.addControl(map, 'measure', {}, 'bottom-left', 'same');

      return {
        ids: plugin.getControlIds(map),
        type: plugin.getControlType(map, 'same'),
        active: plugin.getActiveControlId(map),
      };
    });

    expect(result.ids).toEqual(['same']);
    expect(result.type).toBe('measure');
    expect(result.active).toBe('same');
  });

  test('active control and removal bookkeeping follow the remaining controls', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.terradraw;
      const map = (window as any).__map;
      await plugin.initialize(map);

      await plugin.addControl(map, 'draw', {}, 'top-left', 'draw');
      await plugin.addControl(map, 'measure', {}, 'top-right', 'measure');
      plugin.setActiveControl(map, 'draw');

      const selected = plugin.getActiveControlId(map);
      plugin.removeControl(map, 'draw');
      const afterFirst = {
        ids: plugin.getControlIds(map),
        active: plugin.getActiveControlId(map),
      };

      plugin.removeControl(map, 'measure');
      const afterSecond = {
        ids: plugin.getControlIds(map),
        active: plugin.getActiveControlId(map),
      };

      let unknownActive;
      try {
        plugin.setActiveControl(map, 'missing');
      } catch (error) {
        unknownActive = String(error);
      }

      plugin.removeControl(map, 'missing');
      return { selected, afterFirst, afterSecond, unknownActive };
    });

    expect(result.selected).toBe('draw');
    expect(result.afterFirst).toEqual({ ids: ['measure'], active: 'measure' });
    expect(result.afterSecond).toEqual({ ids: [], active: null });
    expect(result.unknownActive).toContain("Terra Draw control 'missing' was not found");
  });

  test('expanded and delete-confirmation flags can be changed and read per control', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.terradraw;
      const map = (window as any).__map;
      await plugin.initialize(map);

      await plugin.addControl(map, 'draw', { open: true }, 'top-left', 'draw-open');
      await plugin.addControl(map, 'measure', { open: false }, 'top-right', 'measure-closed');

      const initial = {
        open: plugin.getControlExpanded(map, 'draw-open'),
        closed: plugin.getControlExpanded(map, 'measure-closed'),
      };

      plugin.setControlExpanded(map, false, 'draw-open');
      plugin.setControlExpanded(map, true, 'measure-closed');
      const toggled = {
        open: plugin.getControlExpanded(map, 'draw-open'),
        closed: plugin.getControlExpanded(map, 'measure-closed'),
      };

      plugin.setShowDeleteConfirmation(map, true, 'draw-open');
      const confirmation = plugin.getShowDeleteConfirmation(map, 'draw-open');

      return { initial, toggled, confirmation };
    });

    expect(result.initial).toEqual({ open: true, closed: false });
    expect(result.toggled).toEqual({ open: false, closed: true });
    expect(result.confirmation).toBe(true);
  });

  test('modes and drawing state can be driven programmatically', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.terradraw;
      const map = (window as any).__map;
      await plugin.initialize(map);

      await plugin.addControl(
        map,
        'draw',
        { modes: ['point', 'polygon', 'select'], open: true },
        'top-left',
        'draw',
      );

      const initial = {
        mode: plugin.getMode(map, 'draw'),
        drawing: plugin.isDrawingEnabled(map, 'draw'),
      };

      plugin.setMode(map, 'point', 'draw');
      const pointMode = plugin.getMode(map, 'draw');

      plugin.startDrawing(map, 'draw');
      const started = plugin.isDrawingEnabled(map, 'draw');

      plugin.updateModeOptions(map, 'point', { pointColor: '#ff0000' }, 'draw');
      plugin.finishGeometry(map);
      plugin.stopDrawing(map, 'draw');
      const stopped = {
        drawing: plugin.isDrawingEnabled(map, 'draw'),
        mode: plugin.getMode(map, 'draw'),
      };

      plugin.resetActiveMode(map, 'draw');
      const reset = plugin.getMode(map, 'draw');

      return { initial, pointMode, started, stopped, reset };
    });

    expect(result.pointMode).toBe('point');
    expect(result.started).toBe(true);
    expect(result.stopped).toEqual({ drawing: false, mode: 'static' });
    expect(result.reset).not.toBe('static');
  });

  test('features can be added, read, removed and cleared', async ({ page }) => {
    const result = await page.evaluate(async ({ point, second, polygon }) => {
      const plugin = (window as any).__plugins.terradraw;
      const map = (window as any).__map;
      await plugin.initialize(map);
      await plugin.addControl(
        map,
        'draw',
        { modes: ['point', 'polygon', 'select'], open: true },
        'top-left',
        'draw',
      );

      const empty = plugin.getFeatures(map, false, 'draw');
      plugin.addFeatures(map, JSON.stringify(point), 'draw');
      const afterPoint = plugin.getFeatures(map, false, 'draw');

      plugin.addFeatures(map, JSON.stringify(polygon), 'draw');
      const afterPolygon = plugin.getFeatures(map, false, 'draw');
      const selected = plugin.getFeatures(map, true, 'draw');
      const firstId = afterPoint[0].id ?? afterPoint[0].properties?.id;

      plugin.removeFeatures(map, [firstId], 'draw');
      const afterRemove = plugin.getFeatures(map, false, 'draw');

      plugin.clearFeatures(map, 'draw');
      const afterClear = plugin.getFeatures(map, false, 'draw');

      return {
        empty,
        afterPoint,
        afterPolygon,
        selected,
        afterRemove,
        afterClear,
        second: second.geometry.coordinates,
      };
    }, { point: pointFeature, second: secondPointFeature, polygon: polygonFeature });

    expect(result.empty).toEqual([]);
    expect(result.afterPoint).toHaveLength(1);
    expect(result.afterPoint[0].geometry).toEqual(pointFeature.geometry);
    expect(result.afterPolygon).toHaveLength(2);
    expect(result.selected).toEqual([]);
    expect(result.afterRemove).toHaveLength(1);
    expect(result.afterRemove[0].geometry.type).toBe('Polygon');
    expect(result.afterClear).toEqual([]);
  });

  test('change and delete listeners receive feature payloads and unsubscribe', async ({ page }) => {
    const result = await page.evaluate(async ({ point, second }) => {
      const plugin = (window as any).__plugins.terradraw;
      const map = (window as any).__map;
      await plugin.initialize(map);
      await plugin.addControl(map, 'draw', { modes: ['point', 'select'], open: true }, 'top-left', 'draw');

      const calls: any[] = [];
      const reference = {
        invokeMethodAsync: async (method: string, payload: string) => {
          calls.push({ method, payload: JSON.parse(payload) });
        },
      };

      const changeId = plugin.onTerraDrawEvent(map, 'change', reference, 'draw');
      const deleteId = plugin.onTerraDrawDelete(map, reference, 'draw');

      plugin.addFeatures(map, JSON.stringify(point), 'draw');
      await new Promise(resolve => setTimeout(resolve, 30));
      const changed = calls.slice();

      const features = plugin.getFeatures(map, false, 'draw');
      plugin.removeFeatures(map, [features[0].id ?? features[0].properties?.id], 'draw');
      await new Promise(resolve => setTimeout(resolve, 30));
      const deleted = calls.slice();

      plugin.offListener(changeId);
      plugin.offListener(deleteId);
      plugin.addFeatures(map, JSON.stringify(second), 'draw');
      await new Promise(resolve => setTimeout(resolve, 30));

      return { changed, deleted, afterOff: calls.length };
    }, { point: pointFeature, second: secondPointFeature });

    expect(result.changed).toHaveLength(1);
    expect(result.changed[0].payload.type).toBe('create');
    expect(result.changed[0].payload.ids).toHaveLength(1);
    expect(result.changed[0].payload.features).toHaveLength(1);
    expect(result.deleted.length).toBeGreaterThan(result.changed.length);
    expect(result.deleted[result.deleted.length - 1].payload.type).toBe('delete');
    expect(result.afterOff).toBe(result.deleted.length);
  });

  test('measure control options are read back after setters', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.terradraw;
      const map = (window as any).__map;
      await plugin.initialize(map);
      await plugin.addControl(map, 'measure', {}, 'top-left', 'measure');

      const initial = {
        unit: plugin.getMeasureUnitType(map, 'measure'),
        distancePrecision: plugin.getDistancePrecision(map, 'measure'),
        distanceUnit: plugin.getDistanceUnit(map, 'measure'),
        areaPrecision: plugin.getAreaPrecision(map, 'measure'),
        areaUnit: plugin.getAreaUnit(map, 'measure'),
        symbols: plugin.getMeasureUnitSymbols(map, 'measure'),
        elevation: plugin.getComputeElevation(map, 'measure'),
        fontGlyphs: plugin.getFontGlyphs(map, 'measure'),
      };

      plugin.setMeasureUnitType(map, 'imperial', 'measure');
      plugin.setDistancePrecision(map, 1, 'measure');
      plugin.setDistanceUnit(map, 'kilometers', 'measure');
      plugin.setAreaPrecision(map, 3, 'measure');
      plugin.setAreaUnit(map, 'square-meters', 'measure');
      plugin.setComputeElevation(map, true, 'measure');
      plugin.setFontGlyphs(map, 'https://example.test/glyphs/{fontstack}/{range}.pbf', 'measure');
      const symbols = { ...initial.symbols, m: 'M' };
      plugin.setMeasureUnitSymbols(map, symbols, 'measure');

      return {
        initial,
        updated: {
          unit: plugin.getMeasureUnitType(map, 'measure'),
          distancePrecision: plugin.getDistancePrecision(map, 'measure'),
          distanceUnit: plugin.getDistanceUnit(map, 'measure'),
          areaPrecision: plugin.getAreaPrecision(map, 'measure'),
          areaUnit: plugin.getAreaUnit(map, 'measure'),
          elevation: plugin.getComputeElevation(map, 'measure'),
          fontGlyphs: plugin.getFontGlyphs(map, 'measure'),
          symbols: plugin.getMeasureUnitSymbols(map, 'measure'),
        },
        recalc: (() => {
          try {
            plugin.recalc(map, 'measure');
            return 'ok';
          } catch (error) {
            return String(error);
          }
        })(),
      };
    });

    expect(typeof result.initial.unit).toBe('string');
    expect(typeof result.initial.distancePrecision).toBe('number');
    expect(typeof result.initial.areaPrecision).toBe('number');
    expect(result.initial.symbols).toBeTruthy();
    expect(result.initial.elevation).toBe(false);
    expect(result.updated.unit).toBe('imperial');
    expect(result.updated.distancePrecision).toBe(1);
    expect(result.updated.distanceUnit).toBe('kilometers');
    expect(result.updated.areaPrecision).toBe(3);
    expect(result.updated.areaUnit).toBe('square-meters');
    expect(result.updated.elevation).toBe(true);
    expect(result.updated.fontGlyphs).toContain('example.test');
    expect(result.updated.symbols.m).toBe('M');
    expect(result.recalc).toBe('ok');
  });

  test('valhalla control options are read back after setters', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.terradraw;
      const map = (window as any).__map;
      await plugin.initialize(map);
      await plugin.addControl(
        map,
        'valhalla',
        {
          modes: ['routing', 'time-isochrone', 'distance-isochrone'],
          open: true,
          valhallaOptions: { url: 'https://valhalla.example.test/initial' },
        },
        'top-left',
        'valhalla',
      );

      const initialUrl = plugin.getValhallaUrl(map, 'valhalla');
      const initialCosting = plugin.getRoutingCostingModel(map, 'valhalla');

      plugin.setValhallaUrl(map, 'https://valhalla.example.test/route', 'valhalla');
      plugin.setRoutingCostingModel(map, 'bicycle', 'valhalla');
      plugin.setRoutingDistanceUnit(map, 'miles', 'valhalla');
      plugin.setTimeIsochroneCostingModel(map, 'pedestrian', 'valhalla');
      plugin.setDistanceIsochroneCostingModel(map, 'auto', 'valhalla');
      plugin.setIsochroneContours(map, [
        { time: 5, distance: 1, color: '#ff0000' },
        { time: 10, distance: 2, color: '#00ff00' },
      ], 'valhalla');

      return {
        initialUrl,
        initialCosting,
        updated: {
          url: plugin.getValhallaUrl(map, 'valhalla'),
          costing: plugin.getRoutingCostingModel(map, 'valhalla'),
          distanceUnit: plugin.getRoutingDistanceUnit(map, 'valhalla'),
          timeCosting: plugin.getTimeIsochroneCostingModel(map, 'valhalla'),
          distanceCosting: plugin.getDistanceIsochroneCostingModel(map, 'valhalla'),
          contours: plugin.getIsochroneContours(map, 'valhalla'),
        },
        defaults: plugin.getDefaultValhallaControlOptions(),
      };
    });

    expect(typeof result.initialUrl).toBe('string');
    expect(typeof result.initialCosting).toBe('string');
    expect(result.updated).toEqual({
      url: 'https://valhalla.example.test/route',
      costing: 'bicycle',
      distanceUnit: 'miles',
      timeCosting: 'pedestrian',
      distanceCosting: 'auto',
      contours: [
        { time: 5, distance: 1, color: '#ff0000' },
        { time: 10, distance: 2, color: '#00ff00' },
      ],
    });
    expect(result.defaults).toBeTruthy();
  });

  test('library defaults, source ids and conversion helpers are exposed', async ({ page }) => {
    const result = await page.evaluate(async ({ polygon }) => {
      const plugin = (window as any).__plugins.terradraw;
      const map = (window as any).__map;
      await plugin.initialize(map);

      const defaults = {
        control: plugin.getDefaultControlOptions(),
        measure: plugin.getDefaultMeasureControlOptions(),
        valhalla: plugin.getDefaultValhallaControlOptions(),
        symbols: plugin.getDefaultMeasureUnitSymbols(),
        modes: plugin.getDefaultModeOptions(),
        terradrawSources: plugin.getTerradrawSourceIds(),
        measureSources: plugin.getMeasureSourceIds(),
        valhallaSources: plugin.getValhallaSourceIds(),
        awsTiles: plugin.getAwsElevationTiles(),
        mapterhornTiles: plugin.getMapterhornTiles(),
      };

      const measure = plugin.getDefaultMeasureControlOptions();
      const area = JSON.parse(plugin.calcArea(
        JSON.stringify(polygon),
        measure.measureUnitType ?? 'metric',
        measure.areaPrecision ?? 2,
        measure.areaUnit,
        measure.measureUnitSymbols,
      ));
      const distance = JSON.parse(plugin.calcDistance(
        JSON.stringify({
          type: 'Feature',
          properties: {},
          geometry: { type: 'LineString', coordinates: [[0, 0], [0.01, 0.01]] },
        }),
        measure.measureUnitType ?? 'metric',
        measure.distancePrecision ?? 2,
        measure.distanceUnit,
        measure.measureUnitSymbols,
      ));

      await plugin.addControl(map, 'draw', {}, 'top-left', 'draw');
      const styleJson = JSON.stringify({ version: 8, sources: {}, layers: [] });
      const libraryCleaned = JSON.parse(plugin.cleanLibraryStyle(styleJson, {}, [], 'test'));
      const controlCleaned = JSON.parse(plugin.cleanControlStyle(map, styleJson, {}, 'draw'));

      return {
        defaults,
        area,
        distance,
        cleaned: {
          libraryLayers: libraryCleaned.layers.length,
          controlLayers: controlCleaned.layers.length,
        },
      };
    }, { polygon: polygonFeature });

    expect(result.defaults.control).toBeTruthy();
    expect(result.defaults.measure).toBeTruthy();
    expect(result.defaults.valhalla).toBeTruthy();
    expect(result.defaults.symbols).toBeTruthy();
    expect(result.defaults.modes).toBeTruthy();
    expect(Array.isArray(result.defaults.terradrawSources)).toBe(true);
    expect(Array.isArray(result.defaults.measureSources)).toBe(true);
    expect(Array.isArray(result.defaults.valhallaSources)).toBe(true);
    expect(result.defaults.awsTiles).toBeTruthy();
    expect(result.defaults.mapterhornTiles).toBeTruthy();
    expect(Number.isFinite(result.area.properties?.area)).toBe(true);
    expect(typeof result.area.properties?.unit).toBe('string');
    const distanceValue = Array.isArray(result.distance)
      ? result.distance[0]?.properties?.distance
      : result.distance?.properties?.distance;
    expect(Number.isFinite(distanceValue)).toBe(true);
    expect(result.cleaned.libraryLayers).toBe(0);
    expect(result.cleaned.controlLayers).toBe(0);
  });

  test('zoom gestures are disabled and restored with the control lifecycle', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.terradraw;
      const map = (window as any).__map;
      await plugin.initialize(map);

      const before = map.doubleClickZoom.isEnabled();
      plugin.disableMapZoomGestures(map);
      const disabled = map.doubleClickZoom.isEnabled();
      plugin.enableMapZoomGestures(map);
      const restored = map.doubleClickZoom.isEnabled();

      await plugin.addControl(map, 'draw', {}, 'top-left', 'draw');
      const afterAdd = map.doubleClickZoom.isEnabled();
      plugin.disableMapZoomGestures(map);
      const disabledWithControl = map.doubleClickZoom.isEnabled();
      plugin.removeControl(map, 'draw');
      const afterRemove = map.doubleClickZoom.isEnabled();

      return { before, disabled, restored, afterAdd, disabledWithControl, afterRemove };
    });

    expect(result.before).toBe(true);
    expect(result.disabled).toBe(false);
    expect(result.restored).toBe(true);
    expect(result.afterAdd).toBe(true);
    expect(result.disabledWithControl).toBe(false);
    expect(result.afterRemove).toBe(true);
  });

  test('removeAllControls and dispose clean up all controls and allow reattach', async ({ page }) => {
    const result = await page.evaluate(async () => {
      const plugin = (window as any).__plugins.terradraw;
      const map = (window as any).__map;
      const map2 = (window as any).__map2;
      await plugin.initialize(map);
      await plugin.initialize(map2);

      await plugin.addControl(map, 'draw', {}, 'top-left', 'draw');
      await plugin.addControl(map, 'measure', {}, 'top-right', 'measure');
      await plugin.addControl(map2, 'draw', {}, 'top-left', 'draw-2');

      plugin.removeAllControls(map);
      const afterRemoveAll = {
        first: plugin.getControlIds(map),
        second: plugin.getControlIds(map2),
      };

      plugin.dispose(map);
      plugin.dispose(map);
      await plugin.addControl(map, 'draw', {}, 'top-left', 'draw-again');

      return {
        afterRemoveAll,
        afterDispose: plugin.getControlIds(map),
        secondStillThere: plugin.getControlIds(map2),
      };
    });

    expect(result.afterRemoveAll).toEqual({ first: [], second: ['draw-2'] });
    expect(result.afterDispose).toEqual(['draw-again']);
    expect(result.secondStillThere).toEqual(['draw-2']);
  });
});
