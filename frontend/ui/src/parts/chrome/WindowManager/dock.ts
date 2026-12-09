export type Rect = { x: number; y: number; width: number; height: number };

export type DockAxis = 'row' | 'column';
export type DockSide = 'left' | 'right' | 'top' | 'bottom';

export type DockTabs = {
    kind: 'tabs';
    id: string;
    tabs: string[];
    active: string;
};
export type DockDesktop = { kind: 'desktop'; id: string };
export type DockSplit = {
    kind: 'split';
    id: string;
    axis: DockAxis;
    children: DockNode[];
    sizes: number[];
};
export type DockNode = DockTabs | DockDesktop | DockSplit;

export const desktopNodeId = 'desktop';

export const desktopLeaf: DockDesktop = { kind: 'desktop', id: desktopNodeId };

export const axisOf = (side: DockSide): DockAxis =>
    side === 'left' || side === 'right' ? 'row' : 'column';

export const leads = (side: DockSide) => side === 'left' || side === 'top';

const unit: Rect = { x: 0, y: 0, width: 1, height: 1 };

const sum = (values: readonly number[]) =>
    values.reduce((total, value) => total + value, 0);

const weightOf = (split: DockSplit, index: number) => {
    const size = split.sizes[index];
    return size !== undefined && Number.isFinite(size) && size > 0 ? size : 1;
};

export function pathTo(root: DockNode, id: string): DockNode[] | undefined {
    if (root.id === id) return [root];
    if (root.kind !== 'split') return undefined;
    for (const child of root.children) {
        const path = pathTo(child, id);
        if (path) return [root, ...path];
    }
    return undefined;
}

export const findNode = (root: DockNode, id: string) =>
    pathTo(root, id)?.at(-1);

export const contains = (root: DockNode, ancestor: string, id: string) =>
    Boolean(pathTo(root, id)?.some((node) => node.id === ancestor));

export function leaves(root: DockNode): DockTabs[] {
    if (root.kind === 'tabs') return [root];
    if (root.kind === 'desktop') return [];
    return root.children.flatMap(leaves);
}

export function leafWith(
    root: DockNode,
    windowId: string,
): DockTabs | undefined {
    if (root.kind === 'tabs')
        return root.tabs.includes(windowId) ? root : undefined;
    if (root.kind === 'desktop') return undefined;
    for (const child of root.children) {
        const leaf = leafWith(child, windowId);
        if (leaf) return leaf;
    }
    return undefined;
}

export function commonAncestor(root: DockNode, a: string, b: string): string {
    const left = pathTo(root, a) ?? [root];
    const right = pathTo(root, b) ?? [root];
    let shared = root.id;
    for (let i = 0; i < Math.min(left.length, right.length); i++) {
        if (left[i]?.id !== right[i]?.id) break;
        shared = left[i]?.id ?? shared;
    }
    return shared;
}

export function replaceNode(
    root: DockNode,
    id: string,
    next: DockNode,
): DockNode {
    if (root.id === id) return next;
    if (root.kind !== 'split') return root;
    let changed = false;
    const children = root.children.map((child) => {
        const replaced = replaceNode(child, id, next);
        if (replaced !== child) changed = true;
        return replaced;
    });
    return changed ? { ...root, children } : root;
}

export type Renames = Record<string, string>;

function absorb(split: DockSplit, renames: Renames): DockSplit {
    if (
        !split.children.some(
            (child) => child.kind === 'split' && child.axis === split.axis,
        )
    )
        return split;
    const children: DockNode[] = [];
    const sizes: number[] = [];
    split.children.forEach((child, index) => {
        const weight = weightOf(split, index);
        if (child.kind !== 'split' || child.axis !== split.axis) {
            children.push(child);
            sizes.push(weight);
            return;
        }
        renames[child.id] = split.id;
        const total = sum(child.children.map((_, i) => weightOf(child, i)));
        child.children.forEach((grandchild, i) => {
            children.push(grandchild);
            sizes.push((weight * weightOf(child, i)) / total);
        });
    });
    return { ...split, children, sizes };
}

export function removeNode(
    root: DockNode,
    id: string,
): { root: DockNode; renames: Renames } {
    const renames: Renames = {};
    const walk = (node: DockNode): DockNode | null => {
        if (node.id === id) return null;
        if (node.kind !== 'split') return node;
        let changed = false;
        const children: DockNode[] = [];
        const sizes: number[] = [];
        node.children.forEach((child, index) => {
            const next = walk(child);
            if (next !== child) changed = true;
            if (!next) return;
            children.push(next);
            sizes.push(weightOf(node, index));
        });
        if (!changed) return node;
        const [only] = children;
        if (!only) return null;
        if (children.length === 1) {
            renames[node.id] = only.id;
            return only;
        }
        return absorb({ ...node, children, sizes }, renames);
    };
    return { root: walk(root) ?? desktopLeaf, renames };
}

export function insertBeside(
    root: DockNode,
    targetId: string,
    leaf: DockNode,
    side: DockSide,
    mode: 'share' | 'append',
    splitId: string,
): { root: DockNode; wrapped: string | null } {
    const path = pathTo(root, targetId);
    const target = path?.at(-1);
    if (!path || !target) return { root, wrapped: null };
    const axis = axisOf(side);
    const first = leads(side);
    if (mode === 'append' && target.kind === 'split' && target.axis === axis) {
        const share =
            sum(target.children.map((_, i) => weightOf(target, i))) /
            target.children.length;
        const sizes = target.children.map((_, i) => weightOf(target, i));
        const next: DockSplit = {
            ...target,
            children: first
                ? [leaf, ...target.children]
                : [...target.children, leaf],
            sizes: first ? [share, ...sizes] : [...sizes, share],
        };
        return { root: replaceNode(root, target.id, next), wrapped: null };
    }
    const parent = path.at(-2);
    if (mode === 'share' && parent?.kind === 'split' && parent.axis === axis) {
        const index = parent.children.indexOf(target);
        const half = weightOf(parent, index) / 2;
        const children = [...parent.children];
        const sizes = parent.children.map((_, i) => weightOf(parent, i));
        sizes[index] = half;
        const at = first ? index : index + 1;
        children.splice(at, 0, leaf);
        sizes.splice(at, 0, half);
        return {
            root: replaceNode(root, parent.id, { ...parent, children, sizes }),
            wrapped: null,
        };
    }
    const split: DockSplit = {
        kind: 'split',
        id: splitId,
        axis,
        children: first ? [leaf, target] : [target, leaf],
        sizes: [1, 1],
    };
    return { root: replaceNode(root, target.id, split), wrapped: split.id };
}

export function shownNodes(
    root: DockNode,
    leafShown: (leaf: DockTabs) => boolean,
    desktopHidden: boolean,
): Set<string> {
    const anyLeaf = leaves(root).some(leafShown);
    const desktopShown = !desktopHidden || !anyLeaf;
    const shown = new Set<string>();
    const walk = (node: DockNode): boolean => {
        let visible: boolean;
        if (node.kind === 'tabs') visible = leafShown(node);
        else if (node.kind === 'desktop') visible = desktopShown;
        else visible = node.children.map(walk).some(Boolean);
        if (visible) shown.add(node.id);
        return visible;
    };
    if (!walk(root)) shown.add(root.id);
    return shown;
}

export function layoutNodes(
    root: DockNode,
    shown: ReadonlySet<string>,
): Map<string, Rect> {
    const out = new Map<string, Rect>();
    const walk = (node: DockNode, rect: Rect) => {
        if (!shown.has(node.id)) return;
        out.set(node.id, rect);
        if (node.kind !== 'split') return;
        const visible = node.children.flatMap((child, index) =>
            shown.has(child.id)
                ? [{ child, weight: weightOf(node, index) }]
                : [],
        );
        const total = sum(visible.map((entry) => entry.weight)) || 1;
        let done = 0;
        for (const { child, weight } of visible) {
            const start = done / total;
            done += weight;
            const end = done / total;
            walk(
                child,
                node.axis === 'row'
                    ? {
                          x: rect.x + start * rect.width,
                          y: rect.y,
                          width: (end - start) * rect.width,
                          height: rect.height,
                      }
                    : {
                          x: rect.x,
                          y: rect.y + start * rect.height,
                          width: rect.width,
                          height: (end - start) * rect.height,
                      },
            );
        }
    };
    walk(root, unit);
    if (!out.has(root.id)) out.set(root.id, unit);
    return out;
}

export function resolveView(
    root: DockNode,
    shown: ReadonlySet<string>,
    view: string | null,
): string {
    if (!view) return root.id;
    const path = pathTo(root, view) ?? [];
    for (let i = path.length - 1; i >= 0; i--) {
        const node = path[i];
        if (node && shown.has(node.id)) return node.id;
    }
    return root.id;
}

export type Seam = {
    split: string;
    axis: DockAxis;
    before: number;
    after: number;
    rect: Rect;
};

export type Arrangement = {
    view: string;
    rects: Map<string, Rect>;
    norm: Map<string, Rect>;
    scale: { x: number; y: number };
    inView: Set<string>;
    tiles: Set<string>;
    covered: Set<string>;
    seams: Seam[];
};

export type ArrangeOptions = {
    area: { width: number; height: number };
    gap: number;
    tileBelow: { width: number; height: number };
    seamWidth: number;
};

const epsilon = 1e-6;

const intersects = (a: Rect, b: { width: number; height: number }) =>
    a.x < b.width && a.y < b.height && a.x + a.width > 0 && a.y + a.height > 0;

export function arrange(
    root: DockNode,
    shown: ReadonlySet<string>,
    view: string,
    { area, gap, tileBelow, seamWidth }: ArrangeOptions,
): Arrangement {
    const norm = layoutNodes(root, shown);
    const frame = norm.get(view) ?? unit;
    const scale = {
        x: area.width / frame.width,
        y: area.height / frame.height,
    };
    const half = gap / 2;
    const toScreen = (rect: Rect): Rect => {
        const left = (rect.x - frame.x) * scale.x;
        const top = (rect.y - frame.y) * scale.y;
        const right = left + rect.width * scale.x;
        const bottom = top + rect.height * scale.y;
        const inset = (edge: number, bound: number) =>
            Math.abs(edge - bound) < epsilon ? 0 : half;
        const x0 = Math.round(left + inset(rect.x, frame.x));
        const y0 = Math.round(top + inset(rect.y, frame.y));
        const x1 = Math.round(
            right - inset(rect.x + rect.width, frame.x + frame.width),
        );
        const y1 = Math.round(
            bottom - inset(rect.y + rect.height, frame.y + frame.height),
        );
        return {
            x: x0,
            y: y0,
            width: Math.max(0, x1 - x0),
            height: Math.max(0, y1 - y0),
        };
    };
    const rects = new Map<string, Rect>();
    for (const [id, rect] of norm) rects.set(id, toScreen(rect));

    const inView = new Set<string>();
    const tiles = new Set<string>();
    const covered = new Set<string>();
    const seams: Seam[] = [];
    const small = (rect: Rect) =>
        rect.width < tileBelow.width || rect.height < tileBelow.height;

    const walk = (node: DockNode, viewed: boolean, under: boolean) => {
        if (!shown.has(node.id)) return;
        const here = viewed || node.id === view;
        if (here) inView.add(node.id);
        if (under) covered.add(node.id);
        const rect = rects.get(node.id);
        const tiled = here && !under && rect !== undefined && small(rect);
        if (tiled) tiles.add(node.id);
        if (node.kind !== 'split') return;
        const visible = node.children.flatMap((child, index) =>
            shown.has(child.id) ? [{ child, index }] : [],
        );
        if (here && !tiled && !under && rect)
            for (let i = 1; i < visible.length; i++) {
                const a = visible[i - 1];
                const b = visible[i];
                const edge = a && norm.get(a.child.id);
                if (!a || !b || !edge) continue;
                const seam =
                    node.axis === 'row'
                        ? {
                              x:
                                  (edge.x + edge.width - frame.x) * scale.x -
                                  seamWidth / 2,
                              y: rect.y,
                              width: seamWidth,
                              height: rect.height,
                          }
                        : {
                              x: rect.x,
                              y:
                                  (edge.y + edge.height - frame.y) * scale.y -
                                  seamWidth / 2,
                              width: rect.width,
                              height: seamWidth,
                          };
                if (intersects(seam, area))
                    seams.push({
                        split: node.id,
                        axis: node.axis,
                        before: a.index,
                        after: b.index,
                        rect: {
                            x: Math.round(seam.x),
                            y: Math.round(seam.y),
                            width: Math.round(seam.width),
                            height: Math.round(seam.height),
                        },
                    });
            }
        for (const { child } of visible) walk(child, here, under || tiled);
    };
    walk(root, false, false);
    return { view, rects, norm, scale, inView, tiles, covered, seams };
}

export function moveSeam(
    split: DockSplit,
    seam: Pick<Seam, 'before' | 'after'>,
    lengths: { before: number; after: number },
    delta: number,
    minimum: number,
): number[] {
    const sizes = split.children.map((_, i) => weightOf(split, i));
    const a = sizes[seam.before] ?? 1;
    const b = sizes[seam.after] ?? 1;
    const total = lengths.before + lengths.after;
    if (total <= 0) return sizes;
    const floor = Math.min(minimum, total / 2);
    const next = Math.min(
        Math.max(lengths.before + delta, floor),
        total - floor,
    );
    const pair = a + b;
    sizes[seam.before] = (pair * next) / total;
    sizes[seam.after] = pair - (pair * next) / total;
    return sizes;
}

const centre = (rect: Rect) => ({
    x: rect.x + rect.width / 2,
    y: rect.y + rect.height / 2,
});

export function neighbourOf(
    root: DockNode,
    shown: ReadonlySet<string>,
    norm: ReadonlyMap<string, Rect>,
    from: string,
    direction: DockSide,
): string | undefined {
    const path = pathTo(root, from);
    const origin = norm.get(from);
    if (!path || !origin) return undefined;
    const axis = axisOf(direction);
    const step = leads(direction) ? -1 : 1;
    const middle = centre(origin);
    for (let i = path.length - 2; i >= 0; i--) {
        const split = path[i];
        const child = path[i + 1];
        if (split?.kind !== 'split' || !child || split.axis !== axis) continue;
        const index = split.children.indexOf(child);
        for (
            let j = index + step;
            j >= 0 && j < split.children.length;
            j += step
        ) {
            let node = split.children[j];
            if (!node || !shown.has(node.id)) continue;
            let levels = path.length - 1 - (i + 1);
            while (levels > 0 && node.kind === 'split') {
                const visible = node.children.filter((c) => shown.has(c.id));
                const pick: DockNode | undefined =
                    node.axis === axis
                        ? step > 0
                            ? visible[0]
                            : visible.at(-1)
                        : nearest(visible, norm, middle, axis);
                if (!pick) break;
                node = pick;
                levels -= 1;
            }
            return node.id;
        }
    }
    return undefined;
}

function nearest(
    nodes: DockNode[],
    norm: ReadonlyMap<string, Rect>,
    point: { x: number; y: number },
    axis: DockAxis,
): DockNode | undefined {
    let best: DockNode | undefined;
    let distance = Infinity;
    for (const node of nodes) {
        const rect = norm.get(node.id);
        if (!rect) continue;
        const c = centre(rect);
        const d =
            axis === 'row' ? Math.abs(c.y - point.y) : Math.abs(c.x - point.x);
        if (d < distance) {
            best = node;
            distance = d;
        }
    }
    return best;
}

const overlap = (a: Rect, b: Rect) => {
    const width = Math.min(a.x + a.width, b.x + b.width) - Math.max(a.x, b.x);
    const height =
        Math.min(a.y + a.height, b.y + b.height) - Math.max(a.y, b.y);
    return width > 0 && height > 0 ? width * height : 0;
};

export function bestFit(
    norm: ReadonlyMap<string, Rect>,
    target: Rect,
): string | undefined {
    let best: string | undefined;
    let score = 0;
    for (const [id, rect] of norm) {
        const shared = overlap(rect, target);
        const union =
            rect.width * rect.height + target.width * target.height - shared;
        const fit = union > 0 ? shared / union : 0;
        if (fit > score) {
            best = id;
            score = fit;
        }
    }
    return best;
}
