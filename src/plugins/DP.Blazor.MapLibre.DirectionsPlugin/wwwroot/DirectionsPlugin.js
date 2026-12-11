// Directions for DP.Blazor.MapLibre, built on @maplibre/maplibre-gl-directions.
// The pinned upstream version is recorded in wwwroot/directions/VERSION.
//
// A single directions instance is attached per map. Per-map state (the instance and the
// optional loading-indicator control) lives in getMapState, so several maps can host the
// plugin. Upstream methods are promise-based; every mutating export returns that promise.

import { deleteMapState, getMapState } from '../DP.Blazor.MapLibre/PluginRuntime.js';
import MapLibreGlDirections, { LoadingIndicatorControl } from './directions/maplibre-gl-directions.js';

const STATE_KEY = 'DP.Blazor.MapLibre.DirectionsPlugin';

// Listener id -> listener record. This is an index only: the records are owned by the
// per-map directions instance. offListener receives just the listener id from .NET.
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
        throw new Error('Directions plugin is not initialized for a map.');
    }

    return map;
}

function getState(map) {
    return getMapState(requireMap(map), STATE_KEY, () => ({
        directions: null,
        loadingIndicator: null,
        // Listener ids created through onEvent for this map.
        listenerIds: new Set(),
    }));
}

function requireDirections(map) {
    const directions = getState(map).directions;
    if (!directions) {
        throw new Error('Directions is not attached. Call AttachAsync before using it.');
    }

    return directions;
}

/** Converts a C# LngLat ({ lng, lat }) to the [lng, lat] tuple the library expects. */
function toCoordinate(value) {
    if (!value) {
        throw new Error('Directions requires a waypoint coordinate.');
    }

    return [value.lng, value.lat];
}

function fromCoordinate(value) {
    return { lng: value[0], lat: value[1] };
}

function toLngLat(value) {
    return value ? fromCoordinate(value) : undefined;
}

function removeLoadingIndicatorCore(map, state) {
    if (!state.loadingIndicator) {
        return;
    }

    const control = state.loadingIndicator;
    state.loadingIndicator = null;
    try {
        map.removeControl(control);
    } catch (error) {
        console.warn('[Directions] Failed to remove the loading indicator control.', error);
    }
}

function destroyState(map, state) {
    for (const listenerId of [...state.listenerIds]) {
        offListener(listenerId);
    }

    removeLoadingIndicatorCore(map, state);
    if (state.directions) {
        const directions = state.directions;
        state.directions = null;
        try {
            directions.destroy();
        } catch (error) {
            console.warn('[Directions] Failed to destroy the directions instance.', error);
        }
    }
}

/** Called once after the module is imported. Directions has no stylesheet of its own. */
export function initialize(map) {
    getState(map);
}

/**
 * Creates (or replaces) the directions instance on `map`.
 * @param {object} map MapLibre map instance.
 * @param {object} [options] DirectionsOptions serialized from C#.
 */
export function attach(map, options) {
    if (!map) {
        throw new Error('Directions plugin requires a map instance.');
    }

    const state = getState(map);
    destroyState(map, state);

    // Do not mutate the serializer-owned options object.
    state.directions = new MapLibreGlDirections(map, { ...(options ?? {}) });
}

/** Removes the directions instance and everything it drew on `map`. */
export function detach(map) {
    if (!map) {
        return;
    }

    const state = getState(map);
    destroyState(map, state);
    deleteMapState(map, STATE_KEY);
}

/** Releases everything held for one map. */
export function dispose(map) {
    detach(map);
}

// ---------------------------------------------------------------------------------------------------------------
// State
// ---------------------------------------------------------------------------------------------------------------

export function setWaypoints(map, waypoints, profiles) {
    return requireDirections(map).setWaypoints(
        (waypoints ?? []).map(toCoordinate),
        profiles ?? undefined,
    );
}

export function getWaypoints(map) {
    return requireDirections(map).waypoints.map(fromCoordinate);
}

export function addWaypoint(map, waypoint, index) {
    return requireDirections(map).addWaypoint(toCoordinate(waypoint), index ?? undefined);
}

export function removeWaypoint(map, index) {
    return requireDirections(map).removeWaypoint(index);
}

export function setWaypointsBearings(map, bearings) {
    requireDirections(map).waypointsBearings = (bearings ?? []).map(value =>
        value ? [value.bearing, value.tolerance] : undefined);
}

export function getWaypointsBearings(map) {
    return (requireDirections(map).waypointsBearings ?? []).map(value =>
        value ? { bearing: value[0], tolerance: value[1] } : null);
}

export function getInteractive(map) {
    return requireDirections(map).interactive;
}

export function setInteractive(map, value) {
    requireDirections(map).interactive = Boolean(value);
}

export function getHoverable(map) {
    return requireDirections(map).hoverable;
}

export function setHoverable(map, value) {
    requireDirections(map).hoverable = Boolean(value);
}

export function getAllowRouteSwitch(map) {
    return requireDirections(map).allowRouteSwitch;
}

export function setAllowRouteSwitch(map, value) {
    requireDirections(map).allowRouteSwitch = Boolean(value);
}

export function clear(map) {
    requireDirections(map).clear();
}

/** Aborts the routing request that is currently in flight, when there is one. */
export function abort(map) {
    requireDirections(map).abortController?.abort();
}

// ---------------------------------------------------------------------------------------------------------------
// Standard controls
// ---------------------------------------------------------------------------------------------------------------

export function addLoadingIndicator(map, position = 'top-left') {
    if (!map) {
        throw new Error('Directions plugin requires a map instance.');
    }

    const state = getState(map);
    removeLoadingIndicatorCore(map, state);

    const control = new LoadingIndicatorControl(requireDirections(map));
    map.addControl(control, position);
    state.loadingIndicator = control;
}

export function removeLoadingIndicator(map) {
    if (map) {
        removeLoadingIndicatorCore(map, getState(map));
    }
}

// ---------------------------------------------------------------------------------------------------------------
// Listeners
// ---------------------------------------------------------------------------------------------------------------

// Converts an upstream event into the flat, JSON-safe payload .NET deserializes:
// { type, defaultPrevented, index?, coordinates?, initialCoordinates?, newCoordinates?,
//   departSnappointIndex?, directions? }
// The map target and the original DOM event are intentionally omitted: they are cyclic and
// only meaningful inside the browser.
function serializeEvent(event) {
    const data = event?.data ?? {};
    const payload = {
        type: event?.type ?? '',
        defaultPrevented: Boolean(event?.defaultPrevented),
    };

    if (data.index !== undefined) {
        payload.index = data.index;
    }

    if (data.coordinates !== undefined) {
        payload.coordinates = toLngLat(data.coordinates);
    }

    if (data.initialCoordinates !== undefined) {
        payload.initialCoordinates = toLngLat(data.initialCoordinates);
    }

    if (data.newCoordinates !== undefined) {
        payload.newCoordinates = toLngLat(data.newCoordinates);
    }

    if (data.departSnappointIndex !== undefined) {
        payload.departSnappointIndex = data.departSnappointIndex;
    }

    if (data.directions !== undefined) {
        payload.directions = data.directions;
    }

    return payload;
}

/**
 * Subscribes to a directions event.
 * @param {object} map MapLibre map instance.
 * @param {string} eventType Upstream event name, e.g. "addwaypoint".
 * @param {object} dotnetReference .NET callback reference.
 * @returns {string} Listener id used by offListener.
 */
export function onEvent(map, eventType, dotnetReference) {
    const directions = requireDirections(map);
    const state = getState(map);
    const listenerId = createId('directions-listener');
    const record = { active: true, dispose: () => {} };

    const handler = event => {
        if (!record.active) {
            return;
        }

        let payload;
        try {
            payload = JSON.stringify(serializeEvent(event));
        } catch (error) {
            console.error(`[Directions] Failed to build the '${eventType}' payload.`, error);
            return;
        }

        dotnetReference.invokeMethodAsync('Invoke', payload).catch(error => {
            console.error(`[Directions] Failed to deliver the '${eventType}' event to .NET.`, error);
        });
    };

    record.dispose = () => {
        if (!record.active) {
            return;
        }

        record.active = false;
        listenerRecords.delete(listenerId);
        state.listenerIds.delete(listenerId);
        try {
            directions.off(eventType, handler);
        } catch (error) {
            console.warn(`[Directions] Failed to remove the '${eventType}' listener.`, error);
        }
    };

    directions.on(eventType, handler);
    listenerRecords.set(listenerId, record);
    state.listenerIds.add(listenerId);
    return listenerId;
}

export function offListener(listenerId) {
    listenerRecords.get(listenerId)?.dispose();
}
