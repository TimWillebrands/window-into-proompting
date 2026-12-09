import {
    commonAncestor,
    contains,
    type DockNode,
    type DockSide,
    type DockTabs,
    desktopLeaf,
    desktopNodeId,
    findNode,
    insertBeside,
    layoutNodes,
    leafWith,
    leaves,
    neighbourOf,
    pathTo,
    type Renames,
    removeNode,
    replaceNode,
    resolveView,
    shownNodes,
} from './dock';

export type WindowBounds = {
    x: number;
    y: number;
    width: number;
    height: number;
};

export type WindowSize = { width: number; height: number };

export type ManagedWindow = WindowBounds & {
    id: string;
    appId: string;
    title: string;
    icon: string;
    zIndex: number;
    minimized: boolean;
    maximized: boolean;
    restoreBounds: WindowBounds | null;
    props: Record<string, unknown>;
};

export type TabGroup = { tabs: string[]; active: string };

export type DockView = string | null;

export type WindowManagerState = {
    windows: Record<string, ManagedWindow>;
    order: string[];
    focusedId: string | null;
    zCounter: number;
    startMenuOpen: boolean;
    dock: DockNode;
    groups: Record<string, TabGroup>;
    view: DockView;
    back: DockView[];
    ahead: DockView[];
    views: Record<string, DockView>;
    desktopHidden: boolean;
    serial: number;
};

export type SnapEdge = 'left' | 'right' | 'top';

export type OpenWindow = {
    appId: string;
    title: string;
    icon: string;
    id?: string;
    singleton?: boolean;
    bounds?: Partial<WindowBounds>;
    props?: Record<string, unknown>;
    area?: WindowSize;
};

export type WindowAction =
    | ({ type: 'open' } & OpenWindow)
    | { type: 'focus'; id: string }
    | { type: 'close'; id: string }
    | { type: 'minimise'; id: string }
    | { type: 'restore'; id: string }
    | { type: 'maximise'; id: string }
    | { type: 'toggleMaximise'; id: string }
    | { type: 'move'; id: string; x: number; y: number; area?: WindowSize }
    | {
          type: 'resize';
          id: string;
          bounds: WindowBounds;
          minSize?: WindowSize;
          area?: WindowSize;
      }
    | { type: 'snap'; id: string; edge: SnapEdge; area: WindowSize }
    | {
          type: 'dock';
          id: string;
          side: DockSide;
          target?: string;
          whole?: boolean;
      }
    | { type: 'tab'; id: string; into: string; whole?: boolean }
    | {
          type: 'float';
          id: string;
          x: number;
          y: number;
          area?: WindowSize;
          whole?: boolean;
      }
    | { type: 'resizeSplit'; id: string; sizes: number[] }
    | { type: 'zoom'; to: DockView }
    | { type: 'zoomOut' }
    | { type: 'zoomIn'; toward?: string }
    | { type: 'neighbour'; direction: DockSide }
    | { type: 'back' }
    | { type: 'forward' }
    | { type: 'saveView'; slot: number }
    | { type: 'showView'; slot: number }
    | { type: 'toggleDesktop' }
    | { type: 'frame'; id: string }
    | { type: 'setProps'; id: string; props: Record<string, unknown> }
    | { type: 'setTitle'; id: string; title: string; icon?: string }
    | { type: 'startMenu'; open?: boolean };

export const cascadeStep = 24;

const historyLimit = 24;

const defaultSize: WindowSize = { width: 640, height: 480 };

export const emptyDesktop: WindowManagerState = {
    windows: {},
    order: [],
    focusedId: null,
    zCounter: 0,
    startMenuOpen: false,
    dock: desktopLeaf,
    groups: {},
    view: null,
    back: [],
    ahead: [],
    views: {},
    desktopHidden: false,
    serial: 0,
};

const clamp = (value: number, min: number, max: number) =>
    Math.min(Math.max(value, min), Math.max(min, max));

export function clampBounds(
    bounds: WindowBounds,
    area?: WindowSize,
): WindowBounds {
    if (!area) return bounds;
    const width = Math.min(bounds.width, area.width);
    const height = Math.min(bounds.height, area.height);
    return {
        x: clamp(bounds.x, 0, area.width - width),
        y: clamp(bounds.y, 0, area.height - height),
        width,
        height,
    };
}

const boundsOf = (window: ManagedWindow): WindowBounds => ({
    x: window.x,
    y: window.y,
    width: window.width,
    height: window.height,
});

const sameBounds = (a: WindowBounds, b: WindowBounds) =>
    a.x === b.x && a.y === b.y && a.width === b.width && a.height === b.height;

export type WindowPlace =
    | { kind: 'dock'; leaf: DockTabs; tabs: string[]; active: string }
    | { kind: 'float'; host: string; tabs: string[]; active: string };

function groupOf(state: WindowManagerState, id: string) {
    for (const [host, group] of Object.entries(state.groups))
        if (group.tabs.includes(id) && state.windows[host])
            return { host, group };
    return undefined;
}

export function placeOf(
    state: WindowManagerState,
    id: string,
): WindowPlace | undefined {
    if (!state.windows[id]) return undefined;
    const leaf = leafWith(state.dock, id);
    if (leaf) {
        const tabs = leaf.tabs.filter((tab) => state.windows[tab]);
        const active = tabs.includes(leaf.active) ? leaf.active : id;
        return { kind: 'dock', leaf, tabs, active };
    }
    const grouped = groupOf(state, id);
    if (!grouped) return { kind: 'float', host: id, tabs: [id], active: id };
    const tabs = grouped.group.tabs.filter(
        (tab) => state.windows[tab] && !leafWith(state.dock, tab),
    );
    const active = tabs.includes(grouped.group.active)
        ? grouped.group.active
        : grouped.host;
    return { kind: 'float', host: grouped.host, tabs, active };
}

export const nodeOfWindow = (state: WindowManagerState, id: string) =>
    leafWith(state.dock, id)?.id ?? desktopNodeId;

const leafShown = (state: WindowManagerState) => (leaf: DockTabs) =>
    leaf.tabs.some((tab) => {
        const window = state.windows[tab];
        return window !== undefined && !window.minimized;
    });

export const shownOf = (state: WindowManagerState) =>
    shownNodes(state.dock, leafShown(state), state.desktopHidden);

export const currentView = (
    state: WindowManagerState,
    shown: ReadonlySet<string> = shownOf(state),
) => resolveView(state.dock, shown, state.view);

export function isVisible(
    state: WindowManagerState,
    id: string,
    shown: ReadonlySet<string> = shownOf(state),
    view: string = currentView(state, shown),
) {
    const window = state.windows[id];
    const place = placeOf(state, id);
    if (!window || !place || window.minimized || place.active !== id)
        return false;
    const node = place.kind === 'dock' ? place.leaf.id : desktopNodeId;
    return shown.has(node) && contains(state.dock, view, node);
}

export function topWindow(
    state: WindowManagerState,
    except?: string,
): ManagedWindow | undefined {
    const shown = shownOf(state);
    const view = currentView(state, shown);
    let top: ManagedWindow | undefined;
    for (const window of Object.values(state.windows)) {
        if (window.id === except || !isVisible(state, window.id, shown, view))
            continue;
        if (!top || window.zIndex > top.zIndex) top = window;
    }
    return top;
}

const refocus = (state: WindowManagerState): WindowManagerState => {
    if (state.focusedId && isVisible(state, state.focusedId)) return state;
    const focusedId = topWindow(state)?.id ?? null;
    return focusedId === state.focusedId ? state : { ...state, focusedId };
};

const normalView = (state: WindowManagerState, to: DockView): DockView =>
    !to || to === state.dock.id ? null : to;

function go(state: WindowManagerState, to: DockView): WindowManagerState {
    const view = normalView(state, to);
    if (view === state.view) return state;
    if (view && !findNode(state.dock, view)) return state;
    return {
        ...state,
        view,
        back: [...state.back, state.view].slice(-historyLimit),
        ahead: [],
    };
}

function revealNode(state: WindowManagerState, node: string) {
    const view = currentView(state);
    if (contains(state.dock, view, node)) return state;
    return go(state, commonAncestor(state.dock, view, node));
}

const reveal = (state: WindowManagerState, id: string) =>
    revealNode(state, nodeOfWindow(state, id));

function fixRefs(
    state: WindowManagerState,
    before: DockNode,
    renames: Renames,
): WindowManagerState {
    const follow = (id: string) => {
        let at = id;
        for (let hops = 0; renames[at] && hops < 64; hops++)
            at = renames[at] as string;
        return at;
    };
    const fix = (ref: DockView): DockView => {
        if (!ref) return null;
        const path = pathTo(before, ref) ?? [];
        const chain = [
            ref,
            ...path
                .slice(0, -1)
                .reverse()
                .map((n) => n.id),
        ];
        for (const id of chain) {
            const next = follow(id);
            if (findNode(state.dock, next))
                return next === state.dock.id ? null : next;
        }
        return null;
    };
    const views: Record<string, DockView> = {};
    for (const [slot, ref] of Object.entries(state.views))
        views[slot] = fix(ref);
    return {
        ...state,
        view: fix(state.view),
        back: state.back.map(fix),
        ahead: state.ahead.map(fix),
        views,
    };
}

function freshId(state: WindowManagerState, appId: string) {
    let n = state.zCounter + 1;
    while (state.windows[`${appId}-${n}`]) n += 1;
    return `${appId}-${n}`;
}

function raise(
    state: WindowManagerState,
    id: string,
    patch: Partial<ManagedWindow> = {},
): WindowManagerState {
    const window = state.windows[id];
    if (!window) return state;
    const zIndex = state.zCounter + 1;
    const windows = { ...state.windows, [id]: { ...window, ...patch, zIndex } };
    const place = placeOf(state, id);
    const host = place?.kind === 'float' ? place.host : id;
    const frame = windows[host];
    if (host !== id && frame) windows[host] = { ...frame, zIndex };
    return {
        ...state,
        windows,
        order: state.order.filter((entry) => entry !== id).concat(id),
        focusedId: id,
        zCounter: zIndex,
    };
}

function patch(
    state: WindowManagerState,
    id: string,
    changes: Partial<ManagedWindow>,
): WindowManagerState {
    const window = state.windows[id];
    if (!window) return state;
    return {
        ...state,
        windows: { ...state.windows, [id]: { ...window, ...changes } },
    };
}

function patchAll(
    state: WindowManagerState,
    ids: readonly string[],
    changes: Partial<ManagedWindow>,
): WindowManagerState {
    const windows = { ...state.windows };
    let changed = false;
    for (const id of ids) {
        const window = windows[id];
        if (!window) continue;
        const different = (
            Object.keys(changes) as (keyof ManagedWindow)[]
        ).some((key) => window[key] !== changes[key]);
        if (!different) continue;
        windows[id] = { ...window, ...changes };
        changed = true;
    }
    return changed ? { ...state, windows } : state;
}

const hostOf = (state: WindowManagerState, id: string) => {
    const place = placeOf(state, id);
    return place?.kind === 'float' ? place.host : id;
};

function setActive(state: WindowManagerState, id: string): WindowManagerState {
    const place = placeOf(state, id);
    if (!place || place.active === id) return state;
    if (place.kind === 'dock')
        return {
            ...state,
            dock: replaceNode(state.dock, place.leaf.id, {
                ...place.leaf,
                active: id,
            }),
        };
    return {
        ...state,
        groups: {
            ...state.groups,
            [place.host]: { tabs: place.tabs, active: id },
        },
    };
}

const nextTab = (tabs: readonly string[], id: string) => {
    const index = tabs.indexOf(id);
    return tabs[index + 1] ?? tabs[index - 1] ?? id;
};

function detachOne(state: WindowManagerState, id: string): WindowManagerState {
    const leaf = leafWith(state.dock, id);
    if (leaf) {
        const tabs = leaf.tabs.filter((tab) => tab !== id);
        if (tabs.length)
            return {
                ...state,
                dock: replaceNode(state.dock, leaf.id, {
                    ...leaf,
                    tabs,
                    active:
                        leaf.active === id
                            ? nextTab(leaf.tabs, id)
                            : leaf.active,
                }),
            };
        const removed = removeNode(state.dock, leaf.id);
        return fixRefs(
            { ...state, dock: removed.root },
            state.dock,
            removed.renames,
        );
    }
    const grouped = groupOf(state, id);
    if (!grouped) return state;
    const { host, group } = grouped;
    const tabs = group.tabs.filter((tab) => tab !== id);
    const active = group.active === id ? nextTab(group.tabs, id) : group.active;
    const { [host]: _left, ...groups } = state.groups;
    if (host !== id)
        return {
            ...state,
            groups:
                tabs.length > 1
                    ? { ...groups, [host]: { tabs, active } }
                    : groups,
        };
    const frame = state.windows[host];
    const heir = state.windows[active];
    if (!frame || !heir || active === id) return { ...state, groups };
    return {
        ...state,
        windows: {
            ...state.windows,
            [active]: {
                ...heir,
                ...boundsOf(frame),
                zIndex: frame.zIndex,
                minimized: frame.minimized,
                maximized: frame.maximized,
                restoreBounds: frame.restoreBounds,
            },
        },
        groups:
            tabs.length > 1
                ? { ...groups, [active]: { tabs, active } }
                : groups,
    };
}

const detach = (state: WindowManagerState, ids: readonly string[]) =>
    ids.reduce(detachOne, state);

function open(state: WindowManagerState, action: OpenWindow) {
    const id =
        action.id ??
        (action.singleton === false
            ? freshId(state, action.appId)
            : action.appId);
    const existing = state.windows[id];
    const closed = { ...state, startMenuOpen: false };
    if (existing) {
        const props = action.props
            ? { ...existing.props, ...action.props }
            : existing.props;
        return focus(patch(closed, id, { props }), id, true);
    }
    const size = {
        width: action.bounds?.width ?? defaultSize.width,
        height: action.bounds?.height ?? defaultSize.height,
    };
    const bounds = cascade(state, size, action.bounds, action.area);
    const zIndex = state.zCounter + 1;
    const window: ManagedWindow = {
        id,
        appId: action.appId,
        title: action.title,
        icon: action.icon,
        ...bounds,
        zIndex,
        minimized: false,
        maximized: false,
        restoreBounds: null,
        props: action.props ?? {},
    };
    const next: WindowManagerState = {
        ...closed,
        windows: { ...state.windows, [id]: window },
        order: state.order.concat(id),
        focusedId: id,
        zCounter: zIndex,
        desktopHidden: false,
    };
    return reveal(next, id);
}

function cascade(
    state: WindowManagerState,
    size: WindowSize,
    preferred: Partial<WindowBounds> | undefined,
    area: WindowSize | undefined,
) {
    let last: ManagedWindow | undefined;
    for (const window of Object.values(state.windows)) {
        const place = placeOf(state, window.id);
        if (
            window.minimized ||
            place?.kind !== 'float' ||
            place.host !== window.id
        )
            continue;
        if (!last || window.zIndex > last.zIndex) last = window;
    }
    let x = last ? last.x + cascadeStep : (preferred?.x ?? cascadeStep * 2);
    let y = last ? last.y + cascadeStep : (preferred?.y ?? cascadeStep);
    if (area && last) {
        if (y + size.height > area.height) y = cascadeStep;
        if (x + size.width > area.width) x = cascadeStep;
    }
    return clampBounds({ x, y, ...size }, area);
}

function isFront(state: WindowManagerState, id: string) {
    const window = state.windows[id];
    return (
        window !== undefined &&
        state.focusedId === id &&
        window.zIndex === state.zCounter &&
        isVisible(state, id)
    );
}

function focus(
    state: WindowManagerState,
    id: string,
    force = false,
): WindowManagerState {
    const place = placeOf(state, id);
    if (!place) return state;
    if (!force && isFront(state, id)) return state;
    let next = setActive(state, id);
    if (next.windows[id]?.minimized)
        next = patchAll(next, place.tabs, { minimized: false });
    if (place.kind === 'float' && next.desktopHidden)
        next = { ...next, desktopHidden: false };
    return raise(reveal(next, id), id);
}

function close(state: WindowManagerState, id: string) {
    const place = placeOf(state, id);
    if (!place) return state;
    const detached = detach(state, [id]);
    const { [id]: _closed, ...windows } = detached.windows;
    const next: WindowManagerState = {
        ...detached,
        windows,
        order: state.order.filter((entry) => entry !== id),
    };
    if (state.focusedId !== id) return next;
    const heir = place.tabs.length > 1 ? nextTab(place.tabs, id) : null;
    if (heir && isVisible(next, heir)) return { ...next, focusedId: heir };
    return { ...next, focusedId: topWindow(next)?.id ?? null };
}

function minimise(state: WindowManagerState, id: string) {
    const window = state.windows[id];
    const place = placeOf(state, id);
    if (!window || !place || window.minimized) return state;
    const next = patchAll(state, place.tabs, { minimized: true });
    return state.focusedId && place.tabs.includes(state.focusedId)
        ? { ...next, focusedId: topWindow(next)?.id ?? null }
        : next;
}

const isFramed = (state: WindowManagerState, leafId: string) =>
    leafId !== state.dock.id && currentView(state) === leafId;

function unframe(state: WindowManagerState): WindowManagerState {
    return state.back.length ? historyStep(state, -1) : zoomOut(state);
}

function frame(state: WindowManagerState, id: string): WindowManagerState {
    const place = placeOf(state, id);
    const window = state.windows[id];
    if (!place || !window) return state;
    if (place.kind === 'dock') {
        if (isFramed(state, place.leaf.id)) return refocus(unframe(state));
        return raise(go(setActive(state, id), place.leaf.id), id);
    }
    const host = state.windows[place.host];
    if (!host) return state;
    if (host.maximized)
        return raise(patch(state, place.host, { maximized: false }), id);
    const maximised = patch(setActive(state, id), place.host, {
        maximized: true,
        minimized: false,
    });
    return raise(go(maximised, desktopNodeId), id);
}

function maximise(state: WindowManagerState, id: string) {
    const place = placeOf(state, id);
    if (!place) return state;
    if (place.kind === 'dock')
        return isFramed(state, place.leaf.id) && isFront(state, id)
            ? state
            : raise(go(focus(state, id, true), place.leaf.id), id);
    const host = state.windows[place.host];
    if (!host) return state;
    if (host.maximized && isFront(state, id)) return state;
    const next = patch(focus(state, id, true), place.host, {
        maximized: true,
        minimized: false,
    });
    return raise(next, id);
}

function toggleMaximise(state: WindowManagerState, id: string) {
    const place = placeOf(state, id);
    if (!place) return state;
    if (place.kind === 'dock') {
        if (isFramed(state, place.leaf.id)) return refocus(unframe(state));
        return maximise(state, id);
    }
    const host = state.windows[place.host];
    if (!host) return state;
    const next = patch(focus(state, id, true), place.host, {
        maximized: !host.maximized,
        minimized: false,
    });
    return raise(next, id);
}

function restore(state: WindowManagerState, id: string) {
    const window = state.windows[id];
    const place = placeOf(state, id);
    if (!window || !place) return state;
    if (window.minimized) return focus(state, id, true);
    if (place.kind === 'dock') {
        if (isFramed(state, place.leaf.id)) return raise(unframe(state), id);
        return isFront(state, id) ? state : focus(state, id);
    }
    const host = state.windows[place.host];
    if (host?.maximized)
        return raise(patch(state, place.host, { maximized: false }), id);
    return isFront(state, id) ? state : focus(state, id);
}

function move(
    state: WindowManagerState,
    action: Extract<WindowAction, { type: 'move' }>,
) {
    const place = placeOf(state, action.id);
    if (place?.kind !== 'float') return state;
    const window = state.windows[place.host];
    if (!window || window.maximized) return state;
    const size = window.restoreBounds ?? window;
    const bounds = clampBounds(
        { x: action.x, y: action.y, width: size.width, height: size.height },
        action.area,
    );
    if (!window.restoreBounds && sameBounds(bounds, boundsOf(window)))
        return state;
    return patch(state, place.host, { ...bounds, restoreBounds: null });
}

function resize(
    state: WindowManagerState,
    action: Extract<WindowAction, { type: 'resize' }>,
) {
    const place = placeOf(state, action.id);
    if (place?.kind !== 'float') return state;
    const window = state.windows[place.host];
    if (!window || window.maximized) return state;
    const min = action.minSize ?? { width: 0, height: 0 };
    const bounds = clampBounds(
        {
            ...action.bounds,
            width: Math.max(action.bounds.width, min.width),
            height: Math.max(action.bounds.height, min.height),
        },
        action.area,
    );
    if (!window.restoreBounds && sameBounds(bounds, boundsOf(window)))
        return state;
    return patch(state, place.host, { ...bounds, restoreBounds: null });
}

function dock(
    state: WindowManagerState,
    action: Extract<WindowAction, { type: 'dock' }>,
): WindowManagerState {
    const { id, side, target, whole = true } = action;
    const place = placeOf(state, id);
    if (!place) return state;
    if (target && !findNode(state.dock, target)) return state;
    const sources = whole ? place.tabs : [id];
    let next = state;
    let leaf: DockTabs;
    let serial = state.serial;
    if (place.kind === 'dock' && sources.length === place.tabs.length) {
        if (target && contains(state.dock, place.leaf.id, target)) return state;
        const removed = removeNode(state.dock, place.leaf.id);
        next = fixRefs(
            { ...state, dock: removed.root },
            state.dock,
            removed.renames,
        );
        leaf = { ...place.leaf, tabs: place.tabs, active: id };
    } else {
        next = detach(state, sources);
        serial += 1;
        leaf = { kind: 'tabs', id: `t${serial}`, tabs: sources, active: id };
    }
    const anchor = target ?? currentView(next);
    if (!findNode(next.dock, anchor)) return state;
    serial += 1;
    const inserted = insertBeside(
        next.dock,
        anchor,
        leaf,
        side,
        target ? 'share' : 'append',
        `s${serial}`,
    );
    next = { ...next, dock: inserted.root, serial };
    if (!target && inserted.wrapped && next.view === anchor)
        next = { ...next, view: inserted.wrapped };
    next = patchAll(next, sources, { minimized: false });
    next = patch(next, id, { maximized: false });
    return raise(reveal(next, id), id);
}

function tab(
    state: WindowManagerState,
    action: Extract<WindowAction, { type: 'tab' }>,
): WindowManagerState {
    const { id, into, whole = true } = action;
    const place = placeOf(state, id);
    if (!place || !placeOf(state, into)) return state;
    const sources = whole ? place.tabs : [id];
    if (sources.includes(into)) return state;
    let next = detach(state, sources);
    const target = placeOf(next, into);
    if (!target) return state;
    const tabs = [...target.tabs, ...sources];
    if (target.kind === 'dock')
        next = {
            ...next,
            dock: replaceNode(next.dock, target.leaf.id, {
                ...target.leaf,
                tabs,
                active: id,
            }),
        };
    else
        next = {
            ...next,
            groups: { ...next.groups, [target.host]: { tabs, active: id } },
        };
    const host = next.windows[hostOf(next, into)];
    next = patchAll(next, sources, { minimized: host?.minimized ?? false });
    return focus(next, id, true);
}

function float(
    state: WindowManagerState,
    action: Extract<WindowAction, { type: 'float' }>,
): WindowManagerState {
    const { id, x, y, area, whole = true } = action;
    const place = placeOf(state, id);
    const window = state.windows[id];
    if (!place || !window) return state;
    if (place.kind === 'float' && whole) {
        const moved = move(state, { type: 'move', id, x, y, area });
        return focus(moved, id, moved !== state);
    }
    const sources = whole ? place.tabs : [id];
    let next = detach(state, sources);
    next = patch(next, id, {
        ...clampBounds(
            { x, y, width: window.width, height: window.height },
            area,
        ),
        minimized: false,
        maximized: false,
        restoreBounds: null,
    });
    if (sources.length > 1)
        next = {
            ...next,
            groups: { ...next.groups, [id]: { tabs: sources, active: id } },
        };
    next = patchAll(next, sources, { minimized: false });
    return focus({ ...next, desktopHidden: false }, id, true);
}

function snap(
    state: WindowManagerState,
    action: Extract<WindowAction, { type: 'snap' }>,
) {
    if (!state.windows[action.id]) return state;
    if (action.edge === 'top') return maximise(state, action.id);
    return dock(state, { type: 'dock', id: action.id, side: action.edge });
}

function resizeSplit(
    state: WindowManagerState,
    action: Extract<WindowAction, { type: 'resizeSplit' }>,
) {
    const node = findNode(state.dock, action.id);
    if (
        node?.kind !== 'split' ||
        action.sizes.length !== node.children.length ||
        action.sizes.some((size) => !Number.isFinite(size) || size <= 0)
    )
        return state;
    if (action.sizes.every((size, i) => size === node.sizes[i])) return state;
    return {
        ...state,
        dock: replaceNode(state.dock, node.id, {
            ...node,
            sizes: [...action.sizes],
        }),
    };
}

const zoomTo = (state: WindowManagerState, to: DockView) =>
    refocus(go(state, to));

function zoomOut(state: WindowManagerState): WindowManagerState {
    const shown = shownOf(state);
    const view = currentView(state, shown);
    const path = pathTo(state.dock, view) ?? [];
    const norm = layoutNodes(state.dock, shown);
    const here = norm.get(view);
    for (let i = path.length - 2; i >= 0; i--) {
        const node = path[i];
        const rect = node && norm.get(node.id);
        if (!node || !rect) continue;
        if (
            !here ||
            rect.x !== here.x ||
            rect.y !== here.y ||
            rect.width !== here.width ||
            rect.height !== here.height
        )
            return zoomTo(state, node.id);
    }
    return state;
}

function zoomIn(state: WindowManagerState, toward?: string) {
    const shown = shownOf(state);
    const view = currentView(state, shown);
    const node = findNode(state.dock, view);
    if (node?.kind !== 'split') return state;
    const goal =
        toward ??
        (state.focusedId ? nodeOfWindow(state, state.focusedId) : undefined);
    const path = goal ? pathTo(state.dock, goal) : undefined;
    const index = path?.findIndex((entry) => entry.id === view) ?? -1;
    let next: DockNode | undefined =
        path && index >= 0 ? path[index + 1] : undefined;
    if (!next || !shown.has(next.id))
        next = node.children.find((child) => shown.has(child.id));
    while (next?.kind === 'split') {
        const visible = next.children.filter((child) => shown.has(child.id));
        if (visible.length !== 1) break;
        next = visible[0];
    }
    return next ? zoomTo(state, next.id) : state;
}

function neighbour(state: WindowManagerState, direction: DockSide) {
    const shown = shownOf(state);
    const view = currentView(state, shown);
    const norm = layoutNodes(state.dock, shown);
    if (view !== state.dock.id) {
        const to = neighbourOf(state.dock, shown, norm, view, direction);
        return to ? zoomTo(state, to) : state;
    }
    const from = state.focusedId
        ? nodeOfWindow(state, state.focusedId)
        : undefined;
    const to = from && neighbourOf(state.dock, shown, norm, from, direction);
    if (!to) return state;
    let best: ManagedWindow | undefined;
    for (const window of Object.values(state.windows)) {
        if (!isVisible(state, window.id, shown, view)) continue;
        if (!contains(state.dock, to, nodeOfWindow(state, window.id))) continue;
        if (!best || window.zIndex > best.zIndex) best = window;
    }
    return best ? focus(state, best.id) : state;
}

function historyStep(state: WindowManagerState, step: -1 | 1) {
    const from = step < 0 ? state.back : state.ahead;
    if (!from.length) return state;
    const to = from.at(-1) ?? null;
    const rest = from.slice(0, -1);
    const next =
        step < 0
            ? {
                  ...state,
                  view: to,
                  back: rest,
                  ahead: [...state.ahead, state.view],
              }
            : {
                  ...state,
                  view: to,
                  ahead: rest,
                  back: [...state.back, state.view],
              };
    return refocus(next);
}

function toggleDesktop(state: WindowManagerState) {
    if (state.desktopHidden)
        return refocus(
            revealNode({ ...state, desktopHidden: false }, desktopNodeId),
        );
    if (!leaves(state.dock).some(leafShown(state))) return state;
    return refocus({ ...state, desktopHidden: true });
}

const slotKey = (slot: number) =>
    Number.isInteger(slot) && slot >= 1 && slot <= 9 ? String(slot) : null;

export function windowReducer(
    state: WindowManagerState,
    action: WindowAction,
): WindowManagerState {
    switch (action.type) {
        case 'open':
            return open(state, action);
        case 'focus':
            return focus(state, action.id);
        case 'close':
            return close(state, action.id);
        case 'minimise':
            return minimise(state, action.id);
        case 'restore':
            return restore(state, action.id);
        case 'maximise':
            return maximise(state, action.id);
        case 'toggleMaximise':
            return toggleMaximise(state, action.id);
        case 'move':
            return move(state, action);
        case 'resize':
            return resize(state, action);
        case 'snap':
            return snap(state, action);
        case 'dock':
            return dock(state, action);
        case 'tab':
            return tab(state, action);
        case 'float':
            return float(state, action);
        case 'resizeSplit':
            return resizeSplit(state, action);
        case 'zoom':
            return zoomTo(state, action.to);
        case 'zoomOut':
            return zoomOut(state);
        case 'zoomIn':
            return zoomIn(state, action.toward);
        case 'neighbour':
            return neighbour(state, action.direction);
        case 'back':
            return historyStep(state, -1);
        case 'forward':
            return historyStep(state, 1);
        case 'saveView': {
            const key = slotKey(action.slot);
            if (!key || (key in state.views && state.views[key] === state.view))
                return state;
            return { ...state, views: { ...state.views, [key]: state.view } };
        }
        case 'showView': {
            const key = slotKey(action.slot);
            if (!key || !(key in state.views)) return state;
            return zoomTo(state, state.views[key] ?? null);
        }
        case 'toggleDesktop':
            return toggleDesktop(state);
        case 'frame':
            return frame(state, action.id);
        case 'setProps': {
            const window = state.windows[action.id];
            if (!window || window.props === action.props) return state;
            return patch(state, action.id, { props: action.props });
        }
        case 'setTitle': {
            const window = state.windows[action.id];
            const icon = action.icon ?? window?.icon;
            if (
                !window ||
                (window.title === action.title && window.icon === icon)
            )
                return state;
            return patch(state, action.id, { title: action.title, icon });
        }
        case 'startMenu': {
            const open = action.open ?? !state.startMenuOpen;
            return open === state.startMenuOpen
                ? state
                : { ...state, startMenuOpen: open };
        }
    }
}

export const windowActions = {
    open: (options: OpenWindow): WindowAction => ({ type: 'open', ...options }),
    focus: (id: string): WindowAction => ({ type: 'focus', id }),
    close: (id: string): WindowAction => ({ type: 'close', id }),
    minimise: (id: string): WindowAction => ({ type: 'minimise', id }),
    restore: (id: string): WindowAction => ({ type: 'restore', id }),
    maximise: (id: string): WindowAction => ({ type: 'maximise', id }),
    toggleMaximise: (id: string): WindowAction => ({
        type: 'toggleMaximise',
        id,
    }),
    move: (
        id: string,
        position: { x: number; y: number },
        area?: WindowSize,
    ): WindowAction => ({ type: 'move', id, ...position, area }),
    resize: (
        id: string,
        bounds: WindowBounds,
        options: { minSize?: WindowSize; area?: WindowSize } = {},
    ): WindowAction => ({ type: 'resize', id, bounds, ...options }),
    snap: (id: string, edge: SnapEdge, area: WindowSize): WindowAction => ({
        type: 'snap',
        id,
        edge,
        area,
    }),
    dock: (
        id: string,
        side: DockSide,
        options: { target?: string; whole?: boolean } = {},
    ): WindowAction => ({ type: 'dock', id, side, ...options }),
    tab: (
        id: string,
        into: string,
        options: { whole?: boolean } = {},
    ): WindowAction => ({ type: 'tab', id, into, ...options }),
    float: (
        id: string,
        position: { x: number; y: number },
        options: { area?: WindowSize; whole?: boolean } = {},
    ): WindowAction => ({ type: 'float', id, ...position, ...options }),
    resizeSplit: (id: string, sizes: number[]): WindowAction => ({
        type: 'resizeSplit',
        id,
        sizes,
    }),
    zoom: (to: DockView): WindowAction => ({ type: 'zoom', to }),
    zoomOut: (): WindowAction => ({ type: 'zoomOut' }),
    zoomIn: (toward?: string): WindowAction => ({ type: 'zoomIn', toward }),
    neighbour: (direction: DockSide): WindowAction => ({
        type: 'neighbour',
        direction,
    }),
    back: (): WindowAction => ({ type: 'back' }),
    forward: (): WindowAction => ({ type: 'forward' }),
    saveView: (slot: number): WindowAction => ({ type: 'saveView', slot }),
    showView: (slot: number): WindowAction => ({ type: 'showView', slot }),
    toggleDesktop: (): WindowAction => ({ type: 'toggleDesktop' }),
    frame: (id: string): WindowAction => ({ type: 'frame', id }),
    setProps: (id: string, props: Record<string, unknown>): WindowAction => ({
        type: 'setProps',
        id,
        props,
    }),
    setTitle: (id: string, title: string, icon?: string): WindowAction => ({
        type: 'setTitle',
        id,
        title,
        icon,
    }),
    startMenu: (open?: boolean): WindowAction => ({ type: 'startMenu', open }),
};
