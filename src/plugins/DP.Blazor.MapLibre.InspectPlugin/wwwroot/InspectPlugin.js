// Inspect control for DP.Blazor.MapLibre, built on maplibre-gl-inspect.
// The pinned upstream version is recorded in wwwroot/inspect/VERSION.
//
// The control is a single MapLibre control per map. Per-map state (the control instance
// and its toggle listeners) lives in getMapState, so several maps can host the plugin.

import { deleteMapState, getMapState, loadStylesheet } from '../DP.Blazor.MapLibre/PluginRuntime.js';
import { MaplibreInspect } from './inspect/index.js';

const STATE_KEY = 'DP.Blazor.MapLibre.InspectPlugin';
const STYLESHEET_ID = 'maplibre-gl-inspect';

// Listener id -> listener record. This is an index only: the records are owned by the
// per-map state. offListener receives just the listener id from the .NET side.
const listenerRecords = new Map();

let idCounter = 0;

function createId(prefix) {
    if (globalThis.crypto?.randomUUID) {
        return crypto.randomUUID();
    }

    idCounter += 1;
    return `${prefix}-${Date.now().toString(36)}-${idCounter}-${Math.random().toString(36).slice(2, 10)}`;
}

function requireMap(map) {
    if (!map) {
        throw new Error('Inspect plugin is not initialized for a map.');
    }

    return map;
}

function getState(map) {
    return getMapState(requireMap(map), STATE_KEY, () => ({
        control: null,
        // Listener id -> { dotnetReference, active } for toggle callbacks.
        toggleListeners: new Map(),
        // Listener ids created through onToggle for this map.
        listenerIds: new Set(),
    }));
}

function requireControl(map) {
    const control = getState(map).control;
    if (!control) {
        throw new Error('Inspect control is not added to the map.');
    }

    return control;
}

function normalizeOptions(options) {
    if (!options) {
        return {};
    }

    const normalized = { ...options };
    // The upstream API expects the lowercase theme name; C# serializes an enum name.
    if (typeof normalized.theme === 'string') {
        normalized.theme = normalized.theme.toLowerCase();
    }

    // Function options are provided by the plugin, never by the C# caller.
    delete normalized.toggleCallback;
    return normalized;
}

function notifyToggle(state, showInspectMap) {
    const payload = JSON.stringify({ showInspectMap });
    for (const [listenerId, record] of state.toggleListeners) {
        if (!record.active) {
            continue;
        }

        record.dotnetReference.invokeMethodAsync('Invoke', payload).catch(error => {
            console.error(`[Inspect] Failed to deliver the toggle event to .NET (listener ${listenerId}).`, error);
        });
    }
}

function installToggleCallback(state, control) {
    control.options.toggleCallback = showInspectMap => notifyToggle(state, Boolean(showInspectMap));
}

/**
 * Replaces the upstream style swap. Upstream calls map.setStyle without options, so MapLibre
 * tries to diff the generated inspect style against the previous one and can leave stale
 * inspect layers behind (e.g. a source used by an old generated layer cannot be removed).
 * A full style replacement keeps toggle-on/toggle-off symmetric.
 */
function isInspectStyle(map) {
    const style = map?.getStyle?.();
    return !!(style?.metadata && 'maplibregl-inspect:inspect' in style.metadata);
}

function collectSources(map) {
    const style = map?.getStyle?.();
    const sources = {};
    if (!style?.sources) {
        return sources;
    }

    for (const [sourceId, source] of Object.entries(style.sources)) {
        if (source?.type === 'vector') {
            const sourceLayers = new Set();
            for (const layer of style.layers ?? []) {
                if (layer.source === sourceId && typeof layer['source-layer'] === 'string') {
                    sourceLayers.add(layer['source-layer']);
                }
            }

            // When tiles have already loaded, the source knows every vector layer in the tile.
            const tileManager = map.style?.tileManagers?.[sourceId];
            const tileSource = tileManager?.getSource?.();
            if (Array.isArray(tileSource?.vectorLayerIds)) {
                for (const sourceLayer of tileSource.vectorLayerIds) {
                    sourceLayers.add(sourceLayer);
                }
            }

            sources[sourceId] = [...sourceLayers];
        } else if (source?.type === 'geojson') {
            sources[sourceId] = [];
        }
    }

    return sources;
}

function renderInspector(control) {
    const map = control._map;
    if (!map) {
        return;
    }

    if (control._showInspectMap) {
        if (control.options.useInspectStyle && !isInspectStyle(map)) {
            const style = control._inspectStyle();
            if (style) {
                style.metadata = Object.assign({}, style.metadata, { 'maplibregl-inspect:inspect': true });
                map.setStyle(style, { diff: false });
            }
        }
        control._toggle.setMapIcon();
        return;
    }

    if (control._originalStyle && isInspectStyle(map)) {
        const originalStyle = control._originalStyle;
        control._originalStyle = null;
        if (control.options.useInspectStyle) {
            map.setStyle(originalStyle, { diff: false });
        }
        control._popup?.remove();
        control._toggle.setInspectIcon();
    }
}

function clearToggleListeners(state) {
    for (const listenerId of [...state.listenerIds]) {
        offListener(listenerId);
    }
}

function removeControlCore(map, state) {
    if (!state.control) {
        return;
    }

    const control = state.control;
    state.control = null;
    try {
        map.removeControl(control);
    } catch (error) {
        console.warn('[Inspect] Failed to remove the inspect control.', error);
    }
}

/** Loads the control stylesheet once per page. */
export async function initialize() {
    await loadStylesheet(STYLESHEET_ID, new URL('inspect/style.css', import.meta.url).href);
}

/**
 * Adds (or replaces) the inspect control.
 * @param {object} map MapLibre map instance.
 * @param {object} [options] InspectOptions serialized from C#.
 * @param {string} [position] MapLibre control position, e.g. "top-right".
 */
export function addControl(map, options, position = 'top-right') {
    if (!map) {
        throw new Error('Inspect plugin requires a map instance.');
    }

    const state = getState(map);
    removeControlCore(map, state);

    const control = new MaplibreInspect(normalizeOptions(options));
    installToggleCallback(state, control);
    control.render = () => renderInspector(control);
    map.addControl(control, position);
    // When the control is added after the initial map load, the upstream sourcedata listener
    // has no future event to discover sources from. Seed the current vector/geojson sources so
    // the first inspect render already has its generated layers.
    control.sources = Object.assign({}, control.sources, collectSources(map));

    // Upstream captures the pre-inspect style only from later style events. When the control is
    // added after the style has loaded, toggling inspect off would not restore it; seed the capture
    // through the control's own handler. Pinned upstream version: wwwroot/inspect/VERSION.
    if (!control._originalStyle && typeof control._onStyleChange === 'function') {
        control._onStyleChange();
    }

    state.control = control;
}

/** Removes the inspect control and its toggle listeners. Safe to call when it is not added. */
export function removeControl(map) {
    if (!map) {
        return;
    }

    const state = getState(map);
    removeControlCore(map, state);
    clearToggleListeners(state);
}

/** Releases everything held for one map. */
export function dispose(map) {
    if (!map) {
        return;
    }

    removeControl(map);
    deleteMapState(map, STATE_KEY);
}

// ---------------------------------------------------------------------------------------------------------------
// Control members
// ---------------------------------------------------------------------------------------------------------------

export function toggleInspector(map) {
    requireControl(map).toggleInspector();
}

export function setTheme(map, themeName) {
    requireControl(map).setTheme(String(themeName).toLowerCase());
}

export function getTheme(map) {
    return requireControl(map).theme;
}

export function render(map) {
    requireControl(map).render();
}

// ---------------------------------------------------------------------------------------------------------------
// Listeners
// ---------------------------------------------------------------------------------------------------------------

/**
 * Subscribes to the control's toggle callback.
 * @param {object} map MapLibre map instance.
 * @param {object} dotnetReference .NET callback reference.
 * @returns {string} Listener id used by offListener.
 */
export function onToggle(map, dotnetReference) {
    const state = getState(map);
    const listenerId = createId('inspect-toggle');
    const record = { dotnetReference, active: true };

    state.toggleListeners.set(listenerId, record);
    state.listenerIds.add(listenerId);
    listenerRecords.set(listenerId, {
        dispose: () => {
            record.active = false;
            state.toggleListeners.delete(listenerId);
            state.listenerIds.delete(listenerId);
            listenerRecords.delete(listenerId);
        },
    });

    return listenerId;
}

export function offListener(listenerId) {
    listenerRecords.get(listenerId)?.dispose();
}
