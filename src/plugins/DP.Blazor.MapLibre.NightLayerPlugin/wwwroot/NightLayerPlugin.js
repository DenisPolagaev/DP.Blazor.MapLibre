// Night side overlay for DP.Blazor.MapLibre.
//
// No external JavaScript dependency: the night hemisphere is a GeoJSON fill layer that MapLibre
// renders itself. The terminator polygon is rebuilt from the current sun position on attach, on
// SetDate/Refresh and (when the date follows the clock) on a timer. Everything is per map.

import { deleteMapState, getMapState, peekMapState } from '../DP.Blazor.MapLibre/PluginRuntime.js';

const STATE_KEY = 'DP.Blazor.MapLibre.NightLayerPlugin';
const SOURCE_ID = 'nightlayer';
const LAYER_ID = 'nightlayer';

const DEFAULT_COLOR = '#000000';
const DEFAULT_OPACITY = 0.55;
const DEFAULT_UPDATE_INTERVAL = 60000;

// Terminator is sampled every 2 degrees of longitude; smooth enough at map scale and cheap to rebuild.
const SAMPLE_STEP = 2;
const DEG = Math.PI / 180;

function requireMap(map) {
    if (!map) {
        throw new Error('NightLayer plugin is not initialized for a map.');
    }

    return map;
}

function getState(map) {
    return getMapState(requireMap(map), STATE_KEY, () => ({
        date: null,
        color: DEFAULT_COLOR,
        opacity: DEFAULT_OPACITY,
        updateInterval: DEFAULT_UPDATE_INTERVAL,
        beforeLayerId: null,
        timer: null,
    }));
}

function clamp(value, min, max) {
    return Math.min(Math.max(value, min), max);
}

function toDate(value) {
    if (value == null) {
        return null;
    }

    const date = value instanceof Date ? value : new Date(value);
    if (Number.isNaN(date.getTime())) {
        throw new Error(`Invalid NightLayer date: ${value}`);
    }

    return date;
}

/**
 * Low-precision solar position (NOAA-style approximation). Accurate to well under a degree,
 * which is enough for a terminator overlay, and needs no library.
 * @param {Date} [date] UTC instant; now when omitted.
 * @returns {{lng: number, lat: number}} subsolar point in degrees.
 */
function getSubsolarPoint(date = new Date()) {
    const daysSinceJ2000 = (date.getTime() - Date.UTC(2000, 0, 1, 12)) / 86400000;
    const meanLongitude = (280.46 + 0.9856474 * daysSinceJ2000) % 360;
    const meanAnomaly = ((357.528 + 0.9856003 * daysSinceJ2000) % 360) * DEG;
    const eclipticLongitude = (meanLongitude
        + 1.915 * Math.sin(meanAnomaly)
        + 0.02 * Math.sin(2 * meanAnomaly)) * DEG;
    const obliquity = (23.439 - 0.0000004 * daysSinceJ2000) * DEG;

    const declination = Math.asin(Math.sin(obliquity) * Math.sin(eclipticLongitude));
    const rightAscension = Math.atan2(
        Math.cos(obliquity) * Math.sin(eclipticLongitude),
        Math.cos(eclipticLongitude));
    const siderealTime = (280.46061837 + 360.98564736629 * daysSinceJ2000) % 360;

    let longitude = (rightAscension / DEG - siderealTime) % 360;
    longitude = ((longitude + 540) % 360) - 180;

    return { lng: longitude, lat: declination / DEG };
}

/**
 * Builds the night-hemisphere polygon for a date. The boundary is the solar terminator; the
 * polygon is closed over the pole that is currently in darkness.
 * @param {Date|null} date
 */
function buildNightFeature(date) {
    const subsolar = getSubsolarPoint(date ?? new Date());
    // Clamping avoids a division by zero at the equinox; the polygon is still the correct half-world.
    const declination = clamp(subsolar.lat, -89.9999, 89.9999);
    const tanDeclination = Math.tan(declination * DEG);
    const nightSouth = declination > 0;
    const poleLatitude = nightSouth ? -90 : 90;

    const ring = [[-180, poleLatitude]];
    for (let longitude = -180; longitude <= 180; longitude += SAMPLE_STEP) {
        const hourAngle = (longitude - subsolar.lng) * DEG;
        const latitude = Math.atan(-Math.cos(hourAngle) / tanDeclination) / DEG;
        ring.push([longitude, clamp(latitude, -90, 90)]);
    }

    // Close over the dark pole. Both antimeridian points use the same curve latitude, so the
    // ring stays continuous across world copies.
    ring.push([180, poleLatitude]);
    ring.push([-180, poleLatitude]);

    return {
        type: 'Feature',
        properties: {},
        geometry: { type: 'Polygon', coordinates: [ring] },
    };
}

function stopTimer(state) {
    if (state.timer !== null) {
        clearInterval(state.timer);
        state.timer = null;
    }
}

function startTimer(map, state) {
    stopTimer(state);
    if (state.updateInterval > 0 && state.date === null) {
        state.timer = setInterval(() => updateGeometry(map, state), state.updateInterval);
    }
}

function removeLayerAndSource(map) {
    try {
        const layerIds = map.getStyle?.()?.layers
            ?.filter(layer => layer.source === SOURCE_ID)
            .map(layer => layer.id) ?? [];
        if (map.getLayer?.(LAYER_ID) && !layerIds.includes(LAYER_ID)) {
            layerIds.push(LAYER_ID);
        }
        for (const layerId of layerIds) {
            if (map.getLayer?.(layerId)) {
                map.removeLayer(layerId);
            }
        }
    } catch (error) {
        console.warn('[NightLayer] Failed to remove the night layer.', error);
    }

    try {
        if (map.getSource?.(SOURCE_ID)) {
            map.removeSource(SOURCE_ID);
        }
    } catch (error) {
        console.warn('[NightLayer] Failed to remove the night source.', error);
    }
}

function addLayerAndSource(map, state) {
    if (map.getSource(SOURCE_ID)) {
        return;
    }

    map.addSource(SOURCE_ID, {
        type: 'geojson',
        data: buildNightFeature(state.date),
    });

    const layer = {
        id: LAYER_ID,
        type: 'fill',
        source: SOURCE_ID,
        paint: {
            'fill-color': state.color,
            'fill-opacity': state.opacity,
            'fill-antialias': true,
        },
    };

    if (state.beforeLayerId && map.getLayer(state.beforeLayerId)) {
        map.addLayer(layer, state.beforeLayerId);
    } else {
        map.addLayer(layer);
    }
}

function updateGeometry(map, state) {
    const source = map.getSource(SOURCE_ID);
    if (source && typeof source.setData === 'function') {
        source.setData(buildNightFeature(state.date));
        return;
    }

    // The style may have been reloaded and dropped our source; re-add it when the style is ready.
    if (map.isStyleLoaded?.() === false) {
        return;
    }

    try {
        addLayerAndSource(map, state);
    } catch (error) {
        console.warn('[NightLayer] Failed to re-add the night layer.', error);
    }
}

function normalizeOptions(options) {
    const config = options ?? {};
    return {
        date: toDate(config.date),
        color: config.color ?? DEFAULT_COLOR,
        opacity: clamp(config.opacity ?? DEFAULT_OPACITY, 0, 1),
        updateInterval: Math.max(0, config.updateInterval ?? DEFAULT_UPDATE_INTERVAL),
        beforeLayerId: config.beforeLayerId ?? null,
    };
}

/** Called once after the module is imported. No stylesheet or external script is needed. */
export function initialize(map) {
    getState(map);
}

/**
 * Adds (or replaces) the night overlay on `map`.
 * @param {object} map MapLibre map instance.
 * @param {object} [options] NightLayerOptions serialized from C#.
 */
export function attach(map, options) {
    if (!map) {
        throw new Error('NightLayer plugin requires a map instance.');
    }

    const state = getState(map);
    stopTimer(state);
    removeLayerAndSource(map);

    const config = normalizeOptions(options);
    state.date = config.date;
    state.color = config.color;
    state.opacity = config.opacity;
    state.updateInterval = config.updateInterval;
    state.beforeLayerId = config.beforeLayerId;

    addLayerAndSource(map, state);
    startTimer(map, state);
}

/** Removes the overlay from `map`. Safe to call when not attached. */
export function detach(map) {
    if (!map) {
        return;
    }

    const state = peekMapState(map, STATE_KEY);
    if (state) {
        stopTimer(state);
    }
    // Remove any overlay left in the active style even when the module state was already
    // dropped (for example after a style replacement or a remount).
    removeLayerAndSource(map);
    deleteMapState(map, STATE_KEY);
}

/** Releases everything held for `map`. */
export function dispose(map) {
    detach(map);
}

// ---------------------------------------------------------------------------------------------------------------
// Overlay members
// ---------------------------------------------------------------------------------------------------------------

export function getSubsolarPointForDate(map, date) {
    return getSubsolarPoint(toDate(date));
}

export function getDate(map) {
    return getState(map).date?.toISOString() ?? null;
}

export function setDate(map, date) {
    const state = getState(map);
    state.date = toDate(date);
    updateGeometry(map, state);
    startTimer(map, state);
}

export function getOpacity(map) {
    return getState(map).opacity;
}

export function setOpacity(map, opacity) {
    const state = getState(map);
    state.opacity = clamp(opacity, 0, 1);
    if (map.getLayer?.(LAYER_ID)) {
        map.setPaintProperty(LAYER_ID, 'fill-opacity', state.opacity);
    }
}

export function setColor(map, color) {
    const state = getState(map);
    state.color = color;
    if (map.getLayer?.(LAYER_ID)) {
        map.setPaintProperty(LAYER_ID, 'fill-color', state.color);
    }
}

export function getUpdateInterval(map) {
    return getState(map).updateInterval;
}

export function setUpdateInterval(map, interval) {
    const state = getState(map);
    state.updateInterval = Math.max(0, interval);
    startTimer(map, state);
}

/** Recomputes the terminator polygon for the current date without changing any option. */
export function refresh(map) {
    updateGeometry(map, getState(map));
}
