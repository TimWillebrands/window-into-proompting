import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { describe, expect, it } from 'vitest';
import type { Body } from '../../../api/model/body';
import type { Place } from '../../../api/model/place';
import { KIT_SCENES, variedKit } from './kits';
import { targets } from './motion';
import { PREFABS } from './prefabs';
import {
    entrance,
    key,
    parseScene,
    pathIn,
    rows,
    WALKABLE,
    withFurni,
} from './scene';
import {
    asDrafted,
    generateScene,
    modelPrefab,
    placeFurni,
    placeLoose,
    SCENES,
    sceneFor,
} from './scenes';

const SEEDED: Record<string, Record<string, number>> = {
    cafe: {
        counter: 3,
        'window-table': 2,
        booth: 4,
        jukebox: 2,
        records: 2,
        'open-mic': 4,
    },
    lobby: { entrance: 4, sofas: 4, desk: 3, window: 2, 'moon-gate': 3 },
    home: { sofa: 3, desk: 1, kitchen: 3, bed: 2 },
    centre: { bridge: 4, bench: 3, steps: 3, cart: 3, bikes: 2 },
};

const placeOf = (scene: string): Place => ({
    id: `p-${scene}`,
    name: scene,
    kind: scene === 'home' ? 'home' : 'public',
    scene,
    spots: Object.keys(SEEDED[scene]).map((id) => ({ id, name: id })),
});

describe('scenes', () => {
    it.each(Object.keys(SCENES))(
        '%s: a rectangular map with every seeded spot',
        (id) => {
            const lines = rows(SCENES[id].map);
            expect(new Set(lines.map((l) => l.length)).size).toBe(1);
            const s = sceneFor(placeOf(id));
            for (const [spot, capacity] of Object.entries(SEEDED[id])) {
                const slots = s.spots[spot];
                expect(slots, spot).toBeDefined();
                expect(
                    slots.seats.length + slots.stands.length,
                    spot,
                ).toBeGreaterThanOrEqual(capacity);
            }
        },
    );

    it.each(Object.keys(SCENES))(
        '%s: every spot is reachable from the way in',
        (id) => {
            const s = sceneFor(placeOf(id));
            const door = entrance(s);
            expect(WALKABLE.has(s.cells[door.y][door.x].ground)).toBe(true);
            for (const [spot, slots] of Object.entries(s.spots))
                for (const slot of [...slots.stands, ...slots.seats]) {
                    const full = pathIn(s, door, slot.tile);
                    expect(full.at(-1)).toEqual(slot.tile);
                    const path =
                        slot.seat && s.blocked.has(key(slot.tile))
                            ? full.slice(0, -1)
                            : full;
                    const [a, b] = [
                        full[full.length - 1],
                        path[path.length - 1],
                    ];
                    expect(
                        Math.hypot(a.x - b.x, a.y - b.y),
                    ).toBeLessThanOrEqual(2.9);
                    for (const t of path.slice(1))
                        expect(
                            s.blocked.has(key(t)),
                            `${spot} via ${key(t)}`,
                        ).toBe(false);
                    for (let i = 1; i < path.length; i++)
                        expect(
                            Math.abs(path[i].x - path[i - 1].x) +
                                Math.abs(path[i].y - path[i - 1].y),
                            `${spot} step ${i}`,
                        ).toBe(1);
                }
        },
    );

    it('the city centre has canals, a bridge and a door for each Place that opens onto it', () => {
        const s = sceneFor(placeOf('centre'));
        const grounds = new Set(s.cells.flat().map((c) => c.ground));
        for (const g of ['water', 'bridge', 'street', 'quay', 'house'])
            expect(grounds).toContain(g);
        expect(entrance(s, 'cafe')).toEqual({ x: 19, y: 1 });
        expect(entrance(s, 'somewhere-else')).toEqual({ x: 16, y: 19 });
        expect(entrance(s, 'somewhere-else', 'no-such-place')).toEqual({
            x: 16,
            y: 19,
        });
    });

    it('sitters take seats, standers stand', () => {
        const s = sceneFor(placeOf('home'));
        const bodies: Body[] = [
            {
                participantId: 'a',
                placeId: 'p-home',
                spotId: 'sofa',
                posture: 'Sitting',
            },
            {
                participantId: 'b',
                placeId: 'p-home',
                spotId: 'sofa',
                posture: 'Standing',
            },
        ];
        const t = targets(s, 'p-home', bodies);
        expect(t.get('a')?.seat).toBe(true);
        expect(t.get('b')?.seat).toBeFalsy();
    });

    it('hangs decor on back walls and stands the rest on free floor', () => {
        const s = sceneFor(placeOf('home'));
        const loose = placeLoose(s, [
            { furniId: 'decor-1', kind: 'decor', style: 'poster' },
            { furniId: 'decor-2', kind: 'decor', style: 'guitar' },
        ]);
        expect(loose.map((p) => p.p)).toEqual(['poster', 'guitar']);
        const [poster, guitar] = loose;
        const behind =
            poster.rot === 0
                ? s.cells[poster.at[1] - 1][poster.at[0]]
                : s.cells[poster.at[1]][poster.at[0] - 1];
        expect(behind.ground).toBe('wall');
        expect(s.blocked.has(key({ x: guitar.at[0], y: guitar.at[1] }))).toBe(
            false,
        );
    });

    it('draws a room for a Place nobody authored, a prop per spot', () => {
        const place: Place = {
            id: 'x',
            name: 'the library',
            kind: 'public',
            spots: [
                { id: 'shelves', name: 'the bookshelves' },
                { id: 'sofa', name: 'the reading sofa', seat: true },
                { id: 'desk', name: 'the front desk' },
            ],
        };
        const s = parseScene(generateScene(place), PREFABS);
        expect(Object.keys(s.spots)).toEqual(['shelves', 'sofa', 'desk']);
        expect(s.props.map((p) => p.p)).toEqual(['books', 'sofa', 'desk']);
        expect(s.spots.sofa.seats.length).toBe(2);
    });

    it('turns wall props away from the wall behind them, whatever rot they came with', () => {
        const s = parseScene(
            {
                id: 'walls',
                map: '#ww##\n#...#\n#...#\n##D##',
                props: [
                    { p: 'painting', at: [2, 1], rot: 2 },
                    { p: 'noticeboard', at: [1, 2] },
                    { p: 'mirror', at: [1, 1], rot: 1 },
                    { p: 'clock', at: [1, 1], rot: 3 },
                ],
                spots: {},
            },
            PREFABS,
        );
        expect(s.props.map((p) => p.rot)).toEqual([0, 1, 1, 0]);
    });

    it('rejects a map char nobody defined', () => {
        expect(() =>
            parseScene({ id: 'bad', map: '..?..', spots: {} }, PREFABS),
        ).toThrow(/unknown map char/);
    });
});

describe('prefab catalogue', () => {
    it('matches backend/World/Places/prefabs.json, which the place designer prompts with', async () => {
        const { readFileSync } = await import('node:fs');
        const { resolve } = await import('node:path');
        const catalogue: {
            name: string;
            size: number[];
            solid: boolean;
            wall: boolean;
            seats: number;
        }[] = JSON.parse(
            readFileSync(
                resolve(
                    __dirname,
                    '../../../../../backend/World/Places/prefabs.json',
                ),
                'utf8',
            ),
        );
        const library: { models: { name: string }[] } = JSON.parse(
            readFileSync(
                resolve(
                    __dirname,
                    '../../../../../backend/World/Places/library.json',
                ),
                'utf8',
            ),
        );
        expect(
            JSON.parse(
                readFileSync(resolve(__dirname, 'library.json'), 'utf8'),
            ),
        ).toEqual(library);
        const fromLibrary = new Set(library.models.map((m) => m.name));
        const mine = Object.entries(PREFABS)
            .filter(([name]) => !fromLibrary.has(name))
            .map(([name, p]) => ({
                name,
                size: p.size ?? [1, 1],
                solid: p.solid !== false,
                wall: !!p.wall,
                seats: (p.seats ?? []).length,
            }));
        expect(
            catalogue.map(({ name, size, solid, wall, seats }) => ({
                name,
                size,
                solid,
                wall,
                seats,
            })),
        ).toEqual(mine);
    });
});

describe('made and arranged', () => {
    const rooftop: Place = {
        id: 'roof',
        name: 'the Rooftop Bar',
        kind: 'public',
        scene: 'custom',
        wallColour: '#123456',
        customScene: JSON.stringify({
            map: '#ww######\n#.......#\n#.......#\nD.......#\n#.......#\n#########',
            props: [
                { p: 'counter', at: [1, 1] },
                { p: 'dance-floor', at: [4, 2] },
            ],
            spots: { bar: { at: [2, 2] }, 'dance-floor': { at: [5, 3] } },
        }),
        spots: [
            { id: 'bar', name: 'the bar' },
            { id: 'dance-floor', name: 'the dance floor' },
        ],
    };

    it('draws a made Place from its stored scene, in its own colours', () => {
        const s = sceneFor(rooftop);
        expect(s.def.id).toBe('custom:roof');
        expect(s.def.wall).toBe('#123456');
        expect(Object.keys(s.spots)).toEqual(['bar', 'dance-floor']);
    });

    it('recomputes routes when an edit moves a wall without changing the map length', () => {
        const layout = (middle: string) =>
            sceneFor({
                ...rooftop,
                customScene: JSON.stringify({
                    map: [
                        '#######',
                        '#.....#',
                        middle,
                        '#.....#',
                        '###D###',
                    ].join('\n'),
                    spots: {},
                }),
            });
        const from = { x: 1, y: 2 };
        const to = { x: 5, y: 2 };
        const middle = { x: 3, y: 2 };
        const before = layout('#.....#');
        expect(pathIn(before, from, to)).toContainEqual(middle);
        const after = layout('#..#..#');
        expect(after).not.toBe(before);
        expect(pathIn(after, from, to)).not.toContainEqual(middle);
        expect(pathIn(after, from, to).at(-1)).toEqual(to);
    });

    it('previews the new interactive booth with both seats, leaving old features behind', () => {
        const draft = {
            ...rooftop,
            customScene: JSON.stringify({
                map: '#######\n#.....#\n#.....#\n#.....#\n###D###',
                spots: { bar: { at: [3, 2] } },
                furni: {
                    vinyl: { p: 'listening-booth', spot: 'bar', at: [2, 1] },
                },
            }),
            furni: [{ id: 'vinyl', kind: 'feature', spotId: 'bar' }],
        };
        const scene = sceneFor(draft);
        const furni = asDrafted(
            [{ placeId: draft.id, furniId: 'old', kind: 'feature' }],
            draft,
        );
        expect(furni.map((f) => f.furniId)).toEqual(['vinyl']);
        expect(scene.spots.bar.seats).toHaveLength(2);
        expect(placeFurni(scene, furni)).toMatchObject([
            { p: 'listening-booth', at: [2, 1] },
        ]);
    });

    it('falls back to a generated room when a made scene names something unknown', () => {
        const s = sceneFor({
            ...rooftop,
            id: 'bad',
            customScene: JSON.stringify({ map: '..?..', spots: {} }),
        });
        expect(s.def.id).toBe('gen:bad');
    });

    it('stands moved things where their owner put them, drawn from their model, and walks around them', () => {
        const s = sceneFor(rooftop);
        const model = JSON.stringify({
            wall: false,
            parts: [{ box: [0.5, 0.5, 0.5], c: '#ff0000' }],
        });
        const placed = placeFurni(s, [
            {
                furniId: 'cat-lamp',
                kind: 'decor',
                style: 'lamp',
                tileX: 6,
                tileZ: 4,
                rot: 1,
                model,
            },
        ]);
        expect(placed).toHaveLength(1);
        expect(placed[0].at).toEqual([6, 4]);
        expect(placed[0].rot).toBe(1);
        expect(placed[0].p).toBe('model');
        expect(modelPrefab(model)?.parts).toHaveLength(1);
        const w = withFurni(s, placed);
        expect(w.blocked.has('6,4')).toBe(true);
        expect(s.blocked.has('6,4')).toBe(false);
    });

    it('draws a thing as its catalogue model when one was picked, over a generated model', () => {
        const s = sceneFor(rooftop);
        const placed = placeFurni(s, [
            {
                furniId: 'plant',
                kind: 'decor',
                style: 'plant',
                tileX: 6,
                tileZ: 4,
                rot: 0,
                prefab: 'k-potted-plant',
                model: JSON.stringify({
                    parts: [{ box: [0.5, 0.5, 0.5], c: '#f00' }],
                }),
            },
        ]);
        expect(placed[0].p).toBe('k-potted-plant');
        expect(placed[0].prefab).toBe(PREFABS['k-potted-plant']);
    });
});

describe('kit scenes (ADR 0027)', () => {
    type KitSpot = { id: string; capacity: number };
    const kits: { archetype: string; spots: KitSpot[] }[] = JSON.parse(
        readFileSync(
            resolve(__dirname, '../../../../../backend/World/Places/kits.json'),
            'utf8',
        ),
    );
    const opened = (k: (typeof kits)[number]): Place => ({
        id: `kit-${k.archetype}`,
        name: k.archetype,
        kind: 'public',
        scene: 'sketch',
        archetype: k.archetype,
        spots: k.spots.map((s) => ({ id: s.id, name: s.id })),
    });

    it.each(kits.map((k) => [k.archetype, k] as const))(
        '%s: drawn from its kit, every spot with room, reachable from the way in',
        (_, k) => {
            expect(KIT_SCENES[k.archetype]).toBeDefined();
            const s = sceneFor(opened(k));
            expect(s.def.id).toBe(`kit:${k.archetype}`);
            const door = entrance(s);
            for (const spot of k.spots) {
                const slots = s.spots[spot.id];
                expect(slots, spot.id).toBeDefined();
                expect(
                    slots.seats.length + slots.stands.length,
                    spot.id,
                ).toBeGreaterThanOrEqual(spot.capacity);
                for (const slot of [...slots.stands, ...slots.seats])
                    expect(
                        pathIn(s, door, slot.tile).at(-1),
                        `${spot.id} ${key(slot.tile)}`,
                    ).toEqual(slot.tile);
            }
            for (const p of KIT_SCENES[k.archetype].props ?? [])
                expect(PREFABS[p.p], p.p).toBeDefined();
        },
    );
});

describe('entrances by Place id (ADR 0027)', () => {
    it('a door keyed by the id of the Place a Body comes from wins over its scene name', () => {
        const street: Place = {
            id: 'zuid',
            name: 'Zuid',
            kind: 'public',
            scene: 'district',
            customScene: JSON.stringify({
                outdoor: true,
                map: '-----\n-----\n-----\n-----\n-----',
                spots: { square: { at: [2, 2] } },
                entrances: { 'venue-a': [1, 0], sketch: [3, 0], '*': [2, 4] },
            }),
            spots: [{ id: 'square', name: 'the square' }],
        };
        const s = sceneFor(street);
        expect(entrance(s, 'sketch', 'venue-a')).toEqual({ x: 1, y: 0 });
        expect(entrance(s, 'sketch', 'venue-b')).toEqual({ x: 3, y: 0 });
        expect(entrance(s, null, null)).toEqual({ x: 2, y: 4 });
    });
});

describe('varied kits (ADR 0027)', () => {
    it('gives each opened Place its own colours, the same every time', () => {
        const office = (id: string): Place => ({
            id,
            name: 'office',
            kind: 'public',
            scene: 'sketch',
            archetype: 'office',
            spots: [],
        });
        const looks = ['a', 'b', 'c', 'd', 'e'].map((id) => {
            const def = variedKit(KIT_SCENES.office, id);
            return `${def.floor}/${def.wall}`;
        });
        expect(new Set(looks).size).toBeGreaterThan(1);
        expect(variedKit(KIT_SCENES.office, 'a')).toEqual(
            variedKit(KIT_SCENES.office, 'a'),
        );
        expect(sceneFor(office('x')).def.floor).toBe(
            variedKit(KIT_SCENES.office, 'x').floor,
        );
    });
});
