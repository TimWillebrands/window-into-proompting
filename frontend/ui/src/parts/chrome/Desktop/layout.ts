import {
    type Arrangement,
    arrange,
    type DockNode,
    desktopNodeId,
    findNode,
    type Rect,
    replaceNode,
    type Seam,
} from '../WindowManager/dock';
import {
    clampBounds,
    currentView,
    type ManagedWindow,
    placeOf,
    shownOf,
    type WindowManagerState,
    type WindowPlace,
    type WindowSize,
} from '../WindowManager/WindowManager';
import type { Program } from './Desktop';

export const seamWidth = 12;

export const windowDomId = (id: string) => `ui-desktop-window-${id}`;

export type Area = WindowSize & { gap: number; tabs: number };

export type Placement = {
    entry: ManagedWindow;
    program: Program;
    place: WindowPlace;
    frameKey: string;
    frame: Rect;
    rect: Rect;
    striped: boolean;
    docked: string | null;
    hidden: boolean;
    away: boolean;
    tiled: boolean;
    filled: boolean;
    maximised: boolean;
    z: number;
};

export type Layout = {
    state: WindowManagerState;
    arrangement: Arrangement;
    view: string;
    desktop: Rect | undefined;
    placements: Placement[];
    byId: Map<string, Placement>;
    area: Area;
};

const boundsOf = (window: ManagedWindow): Rect => ({
    x: window.x,
    y: window.y,
    width: window.width,
    height: window.height,
});

const fills = (rect: Rect, area: WindowSize) =>
    rect.x === 0 &&
    rect.y === 0 &&
    rect.width === area.width &&
    rect.height === area.height;

export const below = (rect: Rect, strip: number): Rect => ({
    x: rect.x,
    y: rect.y + strip,
    width: rect.width,
    height: Math.max(0, rect.height - strip),
});

export function layOut(
    state: WindowManagerState,
    dock: DockNode,
    programOf: (entry: ManagedWindow) => Program | undefined,
    area: Area,
    tileBelow: WindowSize,
): Layout {
    const shown = shownOf(state);
    const view = currentView(state, shown);
    const arrangement = arrange(dock, shown, view, {
        area,
        gap: area.gap,
        tileBelow,
        seamWidth,
    });
    const desktop = arrangement.rects.get(desktopNodeId);
    const desktopOut =
        !desktop ||
        arrangement.tiles.has(desktopNodeId) ||
        arrangement.covered.has(desktopNodeId);
    const rank = new Map(
        Object.values(state.windows)
            .sort((a, b) => a.zIndex - b.zIndex)
            .map((entry, index) => [entry.id, index]),
    );
    const placements: Placement[] = [];
    for (const entry of Object.values(state.windows)) {
        const z = rank.get(entry.id) ?? 0;
        const program = programOf(entry);
        const place = placeOf(state, entry.id);
        if (!program || !place) continue;
        const active = place.active === entry.id;
        const striped = place.tabs.length > 1;
        if (place.kind === 'dock') {
            const leaf = arrangement.rects.get(place.leaf.id);
            const tiled =
                arrangement.tiles.has(place.leaf.id) ||
                arrangement.covered.has(place.leaf.id);
            const frame = leaf ?? { ...boundsOf(entry), x: 0, y: 0 };
            placements.push({
                entry,
                program,
                place,
                frameKey: place.leaf.id,
                frame,
                rect: striped ? below(frame, area.tabs) : frame,
                striped,
                docked: place.leaf.id,
                hidden: entry.minimized || !active || !leaf || tiled,
                away: !arrangement.inView.has(place.leaf.id),
                tiled,
                filled: Boolean(leaf && fills(leaf, area)),
                maximised: false,
                z: 1 + z,
            });
            continue;
        }
        const host = state.windows[place.host] ?? entry;
        const origin = desktop ?? { x: 0, y: 0, width: 0, height: 0 };
        const local = host.maximized
            ? { x: 0, y: 0, width: origin.width, height: origin.height }
            : clampBounds(boundsOf(host), origin);
        const frame = {
            x: origin.x + local.x,
            y: origin.y + local.y,
            width: local.width,
            height: local.height,
        };
        placements.push({
            entry,
            program,
            place,
            frameKey: place.host,
            frame,
            rect: striped ? below(frame, area.tabs) : frame,
            striped,
            docked: null,
            hidden: entry.minimized || !active || desktopOut,
            away: !arrangement.inView.has(desktopNodeId),
            tiled: false,
            filled: host.maximized && fills(frame, area),
            maximised: host.maximized,
            z: 1000 + z,
        });
    }
    return {
        state,
        arrangement,
        view,
        desktop,
        placements,
        byId: new Map(placements.map((entry) => [entry.entry.id, entry])),
        area,
    };
}

export const placeStyle = (rect: Rect, z?: number) => ({
    zIndex: z,
    width: rect.width,
    height: rect.height,
    transform: `translate(${rect.x}px, ${rect.y}px)`,
});

export const styleOf = (style: ReturnType<typeof placeStyle>) => ({
    width: `${style.width}px`,
    height: `${style.height}px`,
    transform: style.transform,
});

export const withSizes = (root: DockNode, id: string, sizes: number[]) => {
    const node = findNode(root, id);
    return node?.kind === 'split'
        ? replaceNode(root, id, { ...node, sizes })
        : root;
};

export function seamLengths(
    arrangement: Arrangement,
    root: DockNode,
    seam: Seam,
) {
    const split = findNode(root, seam.split);
    if (split?.kind !== 'split') return null;
    const length = (index: number) => {
        const child = split.children[index];
        const rect = child && arrangement.norm.get(child.id);
        if (!rect) return 0;
        return seam.axis === 'row'
            ? rect.width * arrangement.scale.x
            : rect.height * arrangement.scale.y;
    };
    return { split, before: length(seam.before), after: length(seam.after) };
}
