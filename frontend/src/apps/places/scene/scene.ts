import type { Pt } from '../iso/iso';
import { findPath } from '../iso/path';
import { type Prefab, type Seat, turn, turned } from './prefab';

export type Ground =
    | 'void'
    | 'floor'
    | 'wall'
    | 'window'
    | 'door'
    | 'water'
    | 'street'
    | 'quay'
    | 'bridge'
    | 'grass'
    | 'house'
    | 'sand'
    | 'path'
    | 'cobble'
    | 'deck'
    | 'carpet'
    | 'tile'
    | 'stage'
    | 'pond'
    | 'flowers'
    | 'hedge'
    | 'fence'
    | 'snow';

export const FLOOR_STYLES = [
    'planks',
    'checker',
    'tiles',
    'plain',
    'concrete',
] as const;
export const WALL_STYLES = [
    'wainscot',
    'plain',
    'panel',
    'stripes',
    'brick',
] as const;
export const LIGHT_MOODS = [
    'bright',
    'warm',
    'dim',
    'candle',
    'neon',
    'cold',
] as const;
export const AMBIENCES = [
    'dust',
    'fireflies',
    'snow',
    'rain',
    'leaves',
    'petals',
    'embers',
    'bubbles',
    'confetti',
] as const;

export interface HouseStyle {
    sign?: string;
    awning?: string;
    brick?: string;
    storeys?: number;
    gable?: 'step' | 'neck' | 'bell' | 'cornice';
}

export interface Cell {
    ground: Ground;
    prop?: string;
    rot?: number;
    house?: HouseStyle;
}

export interface PropDef {
    p: string;
    at: [number, number];
    rot?: number;
    y?: number;
    tint?: Record<string, string>;
    text?: string;
    spot?: string;
}

export interface SceneDef {
    id: string;
    outdoor?: boolean;
    map: string;
    legend?: Record<string, Cell>;
    props?: PropDef[];
    spots: Record<string, { at: [number, number]; r?: number }>;
    furni?: Record<string, Omit<PropDef, 'p'> & { p?: string }>;
    entrances?: Record<string, [number, number]>;
    floor?: string;
    wall?: string;
    accent?: string;
    floorStyle?: (typeof FLOOR_STYLES)[number];
    wallStyle?: (typeof WALL_STYLES)[number];
    light?: (typeof LIGHT_MOODS)[number];
    ambience?: (typeof AMBIENCES)[number];
    models?: Record<string, unknown>;
    focus?: [number, number];
}

export const LEGEND: Record<string, Cell> = {
    ' ': { ground: 'void' },
    '.': { ground: 'floor' },
    '#': { ground: 'wall' },
    w: { ground: 'window' },
    D: { ground: 'door' },
    '~': { ground: 'water' },
    '=': { ground: 'street' },
    '-': { ground: 'quay' },
    b: { ground: 'bridge' },
    g: { ground: 'grass' },
    H: { ground: 'house' },
    T: { ground: 'quay', prop: 'elm' },
    t: { ground: 'grass', prop: 'elm' },
    i: { ground: 'quay', prop: 'bollard' },
    L: { ground: 'quay', prop: 'street-lamp' },
    B: { ground: 'quay', prop: 'bike' },
    s: { ground: 'sand' },
    ',': { ground: 'path' },
    c: { ground: 'cobble' },
    d: { ground: 'deck' },
    m: { ground: 'carpet' },
    k: { ground: 'tile' },
    S: { ground: 'stage' },
    p: { ground: 'pond' },
    f: { ground: 'flowers' },
    h: { ground: 'hedge' },
    x: { ground: 'fence' },
    n: { ground: 'snow' },
};

export const WALKABLE: ReadonlySet<Ground> = new Set([
    'floor',
    'door',
    'street',
    'quay',
    'bridge',
    'grass',
    'sand',
    'path',
    'cobble',
    'deck',
    'carpet',
    'tile',
    'stage',
    'flowers',
    'snow',
]);

const BACK: ReadonlySet<Ground> = new Set(['wall', 'window', 'door', 'house']);

export const TOP: Record<Ground, number> = {
    void: 0,
    floor: 0,
    wall: 0,
    window: 0,
    door: 0,
    water: -0.4,
    street: -0.04,
    quay: 0,
    bridge: 0.14,
    grass: 0.02,
    house: 0,
    sand: 0,
    path: 0,
    cobble: 0,
    deck: 0.06,
    carpet: 0.015,
    tile: 0,
    stage: 0.3,
    pond: -0.12,
    flowers: 0.02,
    hedge: 0.02,
    fence: 0,
    snow: 0.04,
};

export interface Slot {
    tile: Pt;
    h?: number;
    face?: number;
    seat?: boolean;
}

export interface PlacedProp extends PropDef {
    prefab: Prefab;
    rot: number;
    size: [number, number];
    seed: number;
    furniId?: string;
}

export interface Scene {
    def: SceneDef;
    w: number;
    h: number;
    cells: Cell[][];
    props: PlacedProp[];
    spots: Record<string, { at: Pt; seats: Slot[]; stands: Slot[] }>;
    blocked: Set<string>;
}

export const key = (p: Pt) => `${p.x},${p.y}`;

export function rows(map: string): string[] {
    const lines = map.split('\n');
    while (lines.length && lines[0].trim() === '') lines.shift();
    while (lines.length && lines[lines.length - 1].trim() === '') lines.pop();
    const indent = Math.min(
        ...lines
            .filter((l) => l.trim())
            .map((l) => l.length - l.trimStart().length),
    );
    return lines.map((l) => l.slice(indent).replace(/\s+$/, ''));
}

export function parseScene(
    def: SceneDef,
    prefabs: Record<string, Prefab>,
): Scene {
    const lines = rows(def.map);
    const h = lines.length;
    const w = Math.max(...lines.map((l) => l.length));
    const legend = { ...LEGEND, ...def.legend };
    const cells: Cell[][] = lines.map((line) =>
        Array.from({ length: w }, (_, x) => {
            const ch = line[x] ?? ' ';
            const cell = legend[ch];
            if (!cell)
                throw new Error(`scene ${def.id}: unknown map char '${ch}'`);
            return cell;
        }),
    );
    const props: PlacedProp[] = [];
    const isWall = (x: number, z: number) =>
        ['wall', 'window'].includes(cells[z]?.[x]?.ground ?? 'void');
    const wallRot = (x: number, z: number, rot: number) => {
        const top = isWall(x, z - 1);
        const left = isWall(x - 1, z);
        if (top && left) return rot === 1 ? 1 : 0;
        return top ? 0 : left ? 1 : rot;
    };
    const place = (d: PropDef, furniId?: string) => {
        const prefab = prefabs[d.p];
        if (!prefab) throw new Error(`scene ${def.id}: no prefab '${d.p}'`);
        const rot = prefab.wall
            ? wallRot(d.at[0], d.at[1], d.rot ?? 0)
            : (d.rot ?? 0);
        props.push({
            ...d,
            prefab,
            rot,
            size: turned(prefab.size ?? [1, 1], rot),
            seed: (d.at[0] + 1) * 7919 + (d.at[1] + 1) * 104_729,
            furniId,
        });
    };
    cells.forEach((row, z) => {
        row.forEach((cell, x) => {
            if (cell.prop)
                place({ p: cell.prop, at: [x, z], rot: cell.rot ?? 0 });
        });
    });
    for (const d of def.props ?? []) place(d);

    const ground = (x: number, z: number): Ground =>
        cells[z]?.[x]?.ground ?? 'void';
    const blocked = new Set<string>();
    for (let z = 0; z < h; z++)
        for (let x = 0; x < w; x++)
            if (!WALKABLE.has(ground(x, z))) blocked.add(key({ x, y: z }));
    for (const p of props) {
        if (p.prefab.solid === false || p.prefab.wall) continue;
        for (const t of footprint(p)) blocked.add(key(t));
    }

    const spots: Scene['spots'] = {};
    const taken = new Set<string>();
    for (const [id, s] of Object.entries(def.spots)) {
        const at = { x: s.at[0], y: s.at[1] };
        const seats = props
            .filter((p) => p.spot === id)
            .flatMap((p) =>
                (p.prefab.seats ?? []).map((seat) => seatSlot(p, seat)),
            );
        const r = s.r ?? 2;
        const stands: Slot[] = [];
        for (let dz = -r; dz <= r; dz++)
            for (let dx = -r; dx <= r; dx++) {
                const t = { x: at.x + dx, y: at.y + dz };
                if (blocked.has(key(t)) || taken.has(key(t))) continue;
                if (t.x < 0 || t.y < 0 || t.x >= w || t.y >= h) continue;
                stands.push({ tile: t, face: faceTowards(t, at) });
            }
        const stage = ground(at.x, at.y) === 'stage';
        const rank = (t: Pt) => {
            if (!stage || ground(t.x, t.y) === 'stage') return 0;
            return t.y > at.y ? 1 : 2;
        };
        stands.sort(
            (a, b) =>
                rank(a.tile) - rank(b.tile) ||
                dist(a.tile, at) - dist(b.tile, at) ||
                a.tile.y - b.tile.y ||
                a.tile.x - b.tile.x,
        );
        const kept = stands.slice(0, 8);
        for (const s2 of kept) taken.add(key(s2.tile));
        spots[id] = { at, seats, stands: kept };
    }
    return { def, w, h, cells, props, spots, blocked };
}

export function footprint(p: PlacedProp): Pt[] {
    const out: Pt[] = [];
    for (let dz = 0; dz < p.size[1]; dz++)
        for (let dx = 0; dx < p.size[0]; dx++)
            out.push({ x: p.at[0] + dx, y: p.at[1] + dz });
    return out;
}

export function seatSlot(p: PlacedProp, seat: Seat): Slot {
    const [sw, sd] = p.prefab.size ?? [1, 1];
    const [lx, lz] = turn(
        seat.at[0] + 0.5 - sw / 2,
        seat.at[1] + 0.5 - sd / 2,
        p.rot,
    );
    return {
        tile: {
            x: p.at[0] + p.size[0] / 2 + lx - 0.5,
            y: p.at[1] + p.size[1] / 2 + lz - 0.5,
        },
        h: seat.h + (p.y ?? 0),
        face: (seat.face + p.rot) % 4,
        seat: true,
    };
}

const dist = (a: Pt, b: Pt) => Math.hypot(a.x - b.x, a.y - b.y);

export function faceTowards(from: Pt, to: Pt): number {
    const dx = to.x - from.x;
    const dz = to.y - from.y;
    if (dx === 0 && dz === 0) return 0;
    if (Math.abs(dz) >= Math.abs(dx)) return dz > 0 ? 0 : 2;
    return dx > 0 ? 1 : 3;
}

export const groundAt = (s: Scene, t: Pt): Ground =>
    s.cells[Math.round(t.y)]?.[Math.round(t.x)]?.ground ?? 'void';

export const standHeight = (s: Scene, t: Pt) => TOP[groundAt(s, t)] ?? 0;

export function isFront(s: Scene, x: number, z: number): boolean {
    const g = (dx: number, dz: number) =>
        s.cells[z + dz]?.[x + dx]?.ground ?? 'void';
    return (
        WALKABLE.has(g(-1, 0)) ||
        WALKABLE.has(g(0, -1)) ||
        g(-1, 0) === 'water' ||
        g(0, -1) === 'water'
    );
}

export function facing(s: Scene, x: number, z: number): 'z' | 'x' | null {
    const g = (dx: number, dz: number) =>
        s.cells[z + dz]?.[x + dx]?.ground ?? 'void';
    const open = (gr: Ground) => WALKABLE.has(gr) || gr === 'water';
    if (open(g(0, 1)) && !BACK.has(g(0, 1))) return 'z';
    if (open(g(1, 0)) && !BACK.has(g(1, 0))) return 'x';
    return null;
}

export function entrance(
    s: Scene,
    otherScene?: string | null,
    otherPlaceId?: string | null,
): Pt {
    const e = s.def.entrances ?? {};
    const at =
        (otherPlaceId && e[otherPlaceId]) ||
        (otherScene && e[otherScene]) ||
        e['*'];
    if (at) return { x: at[0], y: at[1] };
    for (let z = 0; z < s.h; z++)
        for (let x = 0; x < s.w; x++)
            if (s.cells[z][x].ground === 'door') return { x, y: z };
    return { x: 0, y: 0 };
}

const pathsByGrid = new WeakMap<Scene, Map<string, Pt[]>>();

const connected = (p: Pt[]) =>
    p.every(
        (t, i) =>
            i === 0 ||
            Math.abs(t.x - p[i - 1].x) + Math.abs(t.y - p[i - 1].y) === 1,
    );

export function pathIn(s: Scene, from: Pt, to: Pt): Pt[] {
    let paths = pathsByGrid.get(s);
    if (!paths) {
        paths = new Map();
        pathsByGrid.set(s, paths);
    }
    const k = `${key(from)}>${key(to)}`;
    const hit = paths.get(k);
    if (hit) return hit;
    let p = findPath(from, to, s.w, s.h, s.blocked);
    if (!connected(p) && s.blocked.has(key(to))) {
        const near: Pt[] = [];
        for (let dz = -2; dz <= 2; dz++)
            for (let dx = -2; dx <= 2; dx++) {
                const t = { x: to.x + dx, y: to.y + dz };
                if (
                    t.x >= 0 &&
                    t.y >= 0 &&
                    t.x < s.w &&
                    t.y < s.h &&
                    !s.blocked.has(key(t))
                )
                    near.push(t);
            }
        near.sort((a, b) => dist(a, to) - dist(b, to));
        for (const n of near) {
            const q = findPath(from, n, s.w, s.h, s.blocked);
            if (connected(q)) {
                p = [...q, to];
                break;
            }
        }
    }
    if (paths.size > 500) paths.clear();
    paths.set(k, p);
    return p;
}

export function withFurni(s: Scene, placed: PlacedProp[]): Scene {
    const extra = placed
        .filter((p) => p.prefab.solid !== false && !p.prefab.wall)
        .flatMap(footprint)
        .map(key);
    if (extra.every((k) => s.blocked.has(k))) return s;
    const blocked = new Set([...s.blocked, ...extra]);
    const spots = Object.fromEntries(
        Object.entries(s.spots).map(([id, sp]) => [
            id,
            {
                ...sp,
                stands: sp.stands.filter((t) => !blocked.has(key(t.tile))),
            },
        ]),
    );
    return { ...s, blocked, spots };
}

export function spotNear(s: Scene, t: Pt): string | null {
    let best: string | null = null;
    let bestD = 3.5;
    for (const [id, sp] of Object.entries(s.spots)) {
        const tiles = [
            sp.at,
            ...sp.seats.map((x) => x.tile),
            ...sp.stands.map((x) => x.tile),
        ];
        const d = Math.min(...tiles.map((x) => dist(x, t)));
        if (d < bestD) {
            best = id;
            bestD = d;
        }
    }
    return best;
}
