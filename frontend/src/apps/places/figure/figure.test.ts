import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { describe, expect, it } from 'vitest';
import type { Look } from '../iso/appearance';
import { anatomy } from './anatomy';
import clips from './clips.gen.json';
import { compileFigure, SCENE_DETAIL } from './compile';
import type { BodyDoc } from './doc';
import { EXTRAS, figureDoc, HAIR, paletteCovers } from './dress';
import { MOVES, standMove, talkMove } from './moves';
import { moveClip, poseTargets } from './pose';
import { SAMPLES } from './samples';
import bodies from './samples.bodies.llm.json';
import designed from './samples.llm.json';
import { BONES, joint, poseFor } from './skeleton';

const LOOK: Look = {
    skin: '#f1c9a5',
    hair: '#5a3a22',
    hairStyle: 'short',
    top: '#d9534f',
    bottom: '#3b3f58',
    accessory: 'none',
    topStyle: 'tshirt',
    bottomStyle: 'jeans',
    shoes: '#2b2b2b',
    shoeStyle: 'sneakers',
    legwear: 'none',
    facialHair: 'none',
    build: 'average',
    bodyType: 'straight',
    height: 'average',
    eyes: '#1d1d1d',
};

const rangeY = (positions: Float32Array, stride = 3) => {
    let lo = Infinity;
    let hi = -Infinity;
    for (let i = 1; i < positions.length; i += stride) {
        lo = Math.min(lo, positions[i]);
        hi = Math.max(hi, positions[i]);
    }
    return [lo, hi];
};

describe('compileFigure', () => {
    it.each(SAMPLES.map((d, i) => [i, d] as const))(
        'builds sample %i soundly and within budget',
        (_, doc) => {
            const c = compileFigure(doc, SCENE_DETAIL);
            const tris = c.layers.reduce((s, l) => s + l.indices.length / 3, 0);
            expect(tris).toBeLessThan(40000);
            for (const l of c.layers) {
                expect(l.positions.every(Number.isFinite)).toBe(true);
                expect(l.normals.every(Number.isFinite)).toBe(true);
                for (let i = 0; i < l.skinWeight.length; i += 4) {
                    const sum =
                        l.skinWeight[i] +
                        l.skinWeight[i + 1] +
                        l.skinWeight[i + 2] +
                        l.skinWeight[i + 3];
                    expect(sum).toBeCloseTo(1, 3);
                }
                for (const b of l.skinIndex)
                    expect(b).toBeLessThan(BONES.length);
                for (const v of l.indices)
                    expect(v).toBeLessThan(l.positions.length / 3);
            }
        },
    );

    it.each([...designed, ...bodies].map((d) => [d.id, d] as const))(
        'compiles real LLM answer %s',
        (_, d) => {
            const c = compileFigure(
                figureDoc({ ...LOOK, design: d.design as Look['design'] }),
                SCENE_DETAIL,
            );
            expect(c.layers.length).toBeGreaterThan(5);
            for (const l of c.layers)
                expect(l.positions.every(Number.isFinite)).toBe(true);
        },
    );

    it('leaves a neck showing above a crew collar', () => {
        const c = compileFigure(figureDoc(LOOK), SCENE_DETAIL);
        const top = c.layers.find((l) => l.paint === 'top');
        const head = c.layers.find((l) => l.kind === 'head');
        const collar = rangeY(top?.positions as Float32Array)[1];
        const chin = rangeY(head?.positions as Float32Array)[0];
        expect(chin - collar).toBeGreaterThan(0.015);
    });

    it.each(['straight', 'pear', 'lanky'])(
        'keeps the skirt pattern continuous and the shirt hem on the %s cut',
        (bodyType) => {
            const c = compileFigure(
                figureDoc({
                    ...LOOK,
                    bodyType,
                    topStyle: 'racer',
                    bottomStyle: 'plaid-skirt',
                    legwear: 'striped-socks',
                }),
                SCENE_DETAIL,
            );
            const panelRange = (paint: string) => {
                const uv = c.layers.find((l) => l.paint === paint)?.uvs;
                if (!uv?.length) throw new Error(`Missing ${paint} texture`);
                return rangeY(uv, 2);
            };
            expect(panelRange('bottom')[0]).toBeGreaterThanOrEqual(0.5);
            expect(panelRange('legwear')[1]).toBeLessThanOrEqual(0.25);
            const top = c.layers.find((l) => l.paint === 'top');
            if (!top?.frame) throw new Error('Missing shirt pattern');
            const [hem] = rangeY(top.positions);
            expect(Math.abs(top.frame.y0 - hem)).toBeLessThan(
                SCENE_DETAIL.voxel,
            );
        },
    );

    it.each(['cat-cans', 'headphones'])(
        'fits %s over the head and clear of the chin',
        (accessory) => {
            const doc = figureDoc({ ...LOOK, accessory });
            const c = compileFigure(doc, SCENE_DETAIL);
            const bands = c.layers.filter(
                (layer) => layer.name === doc.extras[0].name,
            );
            expect(bands.length).toBeGreaterThan(0);
            const posed = poseFor(doc.body);
            const { headC, headH } = anatomy(
                posed,
                doc.body,
                doc.face,
                SCENE_DETAIL.voxel,
            );
            for (const layer of bands) {
                expect(rangeY(layer.positions)[0]).toBeGreaterThan(
                    headC[1] - headH * 0.3,
                );
            }
            expect(rangeY(bands[0].positions)[1]).toBeGreaterThan(
                headC[1] + headH * 0.46,
            );
        },
    );

    it('keeps a baggy shirt inside a fitted jacket', () => {
        const doc = figureDoc(LOOK);
        const inner = { ...doc.top, fit: 1, sleeve: 1 };
        const jacket = { ...doc.top, fit: 0.1, sleeve: 1, hem: 0.6 };
        const alone = compileFigure({ ...doc, top: inner }, SCENE_DETAIL);
        const worn = compileFigure(
            { ...doc, top: inner, outer: jacket },
            SCENE_DETAIL,
        );
        const tris = (c: typeof alone) =>
            (c.layers.find((l) => l.paint === 'top')?.indices.length ?? 0) / 3;
        expect(tris(worn)).toBeLessThan(tris(alone) * 0.2);
    });

    it('stops a short sleeve above the long one under it', () => {
        const doc = figureDoc(LOOK);
        const tee = { ...doc.top, sleeve: 0.28 };
        const under = { ...doc.top, sleeve: 1, fit: 0.1 };
        const c = compileFigure({ ...doc, top: tee, under }, SCENE_DETAIL);
        const layer = c.layers.find((l) => l.paint === 'top');
        let lowest = Infinity;
        const positions = layer?.positions as Float32Array;
        for (let i = 0; i < positions.length; i += 3)
            if (Math.abs(positions[i]) > 0.25)
                lowest = Math.min(lowest, positions[i + 1]);
        expect(lowest).toBeGreaterThan(0.74);
    });

    it.each(['straight', 'athletic', 'heavyset', 'hourglass'])(
        'keeps a %s pair of legs apart in the mesh, so they part cleanly',
        (bodyType) => {
            const doc = figureDoc({
                ...LOOK,
                bodyType,
                legwear: 'tights',
                bottomStyle: 'mini-skirt',
            });
            const c = compileFigure(doc, SCENE_DETAIL);
            const below = 0.38 * c.H;
            for (const l of c.layers) {
                if (l.kind === 'hair' || l.kind === 'head') continue;
                for (let t = 0; t < l.indices.length; t += 3) {
                    const tri = [
                        l.indices[t],
                        l.indices[t + 1],
                        l.indices[t + 2],
                    ];
                    if (tri.some((v) => l.positions[v * 3 + 1] > below))
                        continue;
                    const xs = tri.map((v) => l.positions[v * 3]);
                    expect(
                        Math.min(...xs) < 0 && Math.max(...xs) > 0,
                        l.name,
                    ).toBe(false);
                }
            }
        },
    );

    it.each(['straight', 'heavyset', 'lanky'])(
        'shows no skin through full-length trousers on a %s body',
        (bodyType) => {
            const c = compileFigure(
                figureDoc({ ...LOOK, bodyType }),
                SCENE_DETAIL,
            );
            const skin = c.layers.find((l) => l.name === 'skin') as NonNullable<
                (typeof c.layers)[number]
            >;
            let bare = 0;
            for (let t = 0; t < skin.indices.length; t += 3) {
                const y = skin.positions[skin.indices[t] * 3 + 1];
                if (y > 0.12 * c.H && y < 0.36 * c.H) bare++;
            }
            expect(bare).toBe(0);
        },
    );

    it('stands on the floor', () => {
        const c = compileFigure(figureDoc(LOOK), SCENE_DETAIL);
        const shoes = c.layers.find((l) => l.name === 'shoes');
        expect(rangeY(shoes?.positions as Float32Array)[0]).toBeCloseTo(
            -c.lift,
            1,
        );
    });

    it('survives every hairstyle and extra', { timeout: 30000 }, () => {
        for (const hairStyle of Object.keys(HAIR)) {
            const c = compileFigure(
                figureDoc({ ...LOOK, hairStyle }),
                SCENE_DETAIL,
            );
            expect(c.layers.find((l) => l.kind === 'head')).toBeTruthy();
        }
        for (const accessory of Object.keys(EXTRAS)) {
            const c = compileFigure(
                figureDoc({ ...LOOK, accessory }),
                SCENE_DETAIL,
            );
            if (accessory !== 'none')
                expect(c.layers.some((l) => l.positions.length > 0)).toBe(true);
        }
    });
});

function shapeOf(look: Partial<Look>, body: Partial<BodyDoc> = {}) {
    const doc = figureDoc({ ...LOOK, ...look });
    const b = { ...doc.body, ...body };
    const posed = poseFor(b);
    const a = anatomy(posed, b, doc.face, 0.02);
    const bustY = a.torso.at(0.72)[1];
    let front = 0;
    while (a.chest(0.04 * a.H, bustY, front) < 0) front += 0.001;
    return {
        hip: a.torso.radii(0.16)[0],
        waist: a.torso.radii(0.52)[0],
        chest: a.torso.radii(0.74)[0],
        belly: a.torso.radii(0.52)[1],
        shoulder: joint(posed, 'upperarm_l')[0],
        hipLine: joint(posed, 'thigh_l')[0] + a.legL.radii(0)[0],
        front: front / a.H,
    };
}

describe('body types', () => {
    it('widens the shoulder line without pulling the arms behind the torso', () => {
        const { body } = figureDoc(LOOK);
        const narrow = joint(poseFor({ ...body, shoulders: 0 }), 'upperarm_l');
        const broad = joint(poseFor({ ...body, shoulders: 1 }), 'upperarm_l');
        expect(broad[0]).toBeGreaterThan(narrow[0]);
        expect(broad[1]).toBeCloseTo(narrow[1], 4);
        expect(broad[2]).toBeCloseTo(narrow[2], 4);
        expect(Math.abs(broad[2])).toBeLessThan(0.01);
    });

    it('changes the drop independently of shoulder width and keeps both sides level', () => {
        const { body } = figureDoc(LOOK);
        const socket = (shoulderSlope?: number) =>
            joint(poseFor({ ...body, shoulderSlope }), 'upperarm_l');
        const flat = socket(0);
        const relaxed = socket();
        const sloped = socket(1);
        expect(flat[1]).toBeGreaterThan(relaxed[1]);
        expect(relaxed[1]).toBeGreaterThan(sloped[1]);
        expect(relaxed).toEqual(socket(0.5));
        expect(flat[0]).toBeCloseTo(sloped[0], 4);
        const right = joint(poseFor(body), 'upperarm_r');
        expect(right[0]).toBeCloseTo(-relaxed[0], 4);
        expect(right[1]).toBeCloseTo(relaxed[1], 4);
    });

    it.each(['lanky', 'athletic', 'heavyset', 'hourglass'])(
        'keeps the neck connected to both %s arm joints at the extremes',
        (bodyType) => {
            const doc = figureDoc({ ...LOOK, bodyType });
            for (const shoulderSlope of [0, 1]) {
                const body = { ...doc.body, shoulderSlope };
                const posed = poseFor(body);
                const shape = anatomy(
                    posed,
                    body,
                    doc.face,
                    SCENE_DETAIL.voxel,
                );
                for (const arm of [shape.armL, shape.armR]) {
                    for (let i = 0; i <= 10; i++) {
                        const t = i / 10;
                        const y = shape.neck.a[1] * (1 - t) + arm.a[1] * t;
                        expect(
                            shape.trunk(arm.a[0] * t, y, arm.a[2]),
                        ).toBeLessThan(-SCENE_DETAIL.voxel);
                    }
                }
            }
        },
    );

    it('draws a straight body with no waist to speak of', () => {
        const s = shapeOf({ bodyType: 'straight' });
        expect(s.waist / s.hip).toBeGreaterThan(0.9);
        expect(s.chest).toBeGreaterThan(s.hip);
    });

    it('tapers an athletic body from the shoulders', () => {
        const athletic = shapeOf({ bodyType: 'athletic' });
        expect(athletic.chest / athletic.waist).toBeGreaterThan(1.25);
        expect(athletic.shoulder).toBeGreaterThan(
            shapeOf({ bodyType: 'straight' }).shoulder,
        );
    });

    it('keeps hips under the chest on a straight or athletic body', () => {
        for (const bodyType of ['straight', 'athletic']) {
            const s = shapeOf({ bodyType });
            expect(s.hipLine).toBeLessThan(s.chest);
        }
    });

    it('keeps the hourglass for hourglasses', () => {
        const s = shapeOf({ bodyType: 'hourglass' });
        expect(s.waist / s.hip).toBeLessThan(0.7);
    });

    it('puts a pear widest at the hips', () => {
        const s = shapeOf({ bodyType: 'pear' });
        expect(s.hip).toBeGreaterThan(s.chest);
    });

    it('gives a heavyset body a belly', () => {
        expect(shapeOf({ bodyType: 'heavyset' }).belly).toBeGreaterThan(
            shapeOf({ bodyType: 'straight' }).belly * 1.5,
        );
    });

    it('only draws a bust on a body with curves', () => {
        const flat = shapeOf({ bodyType: 'straight' });
        const curvy = shapeOf({ bodyType: 'hourglass' });
        expect(curvy.front - flat.front).toBeGreaterThan(0.012);
    });

    it('reads an LLM middle-of-the-road curve as mostly straight', () => {
        const s = shapeOf({}, { curve: 0.45, shoulders: 0.45, hips: 0.45 });
        expect(s.waist / s.hip).toBeGreaterThan(0.8);
    });

    it('draws designs from before muscle and belly existed', () => {
        const old = {
            skin: '#f1c9a5',
            height: 0.5,
            build: 0.4,
            curve: 0.5,
            shoulders: 0.5,
            hips: 0.5,
            legs: 0.5,
            head: 0.5,
        };
        const c = compileFigure(
            figureDoc({ ...LOOK, design: { body: old } }),
            SCENE_DETAIL,
        );
        for (const l of c.layers)
            expect(l.positions.every(Number.isFinite)).toBe(true);
    });
});

describe('figureDoc', () => {
    it('lays a design over the palette, slot by slot', () => {
        const doc = figureDoc({
            ...LOOK,
            accessory: 'glasses',
            design: {
                shoes: {
                    kind: 'platform',
                    color: '#111111',
                    sole: '#222222',
                    trim: '#333333',
                    platform: 1,
                },
                extras: [{ name: 'chain', socket: 'waist', blobs: [] }],
            },
        });
        expect(doc.shoes.kind).toBe('platform');
        expect(doc.top.color).toBe(LOOK.top);
        expect(doc.extras.map((e) => e.name)).toEqual(['glasses', 'chain']);
    });

    it('preserves a designed face when restyling the hair', () => {
        const { face } = figureDoc(LOOK);
        const styled = { ...LOOK, hairStyle: 'scene', hair: '#e57fb0' };
        expect(figureDoc(styled).face.eyes.wing).toBeGreaterThan(
            face.eyes.wing,
        );
        expect(figureDoc({ ...styled, design: { face } }).face).toEqual(face);
    });

    it('lets a dye through a designed cut', () => {
        const hair = { cap: 1, zones: [] } as unknown as NonNullable<
            Look['design']
        >['hair'];
        expect(
            figureDoc({ ...LOOK, hair: '#e57fb0', design: { hair } }).hair
                .color,
        ).toBe('#e57fb0');
    });

    it('covers every value on the backend palette', () => {
        const source = readFileSync(
            resolve(
                __dirname,
                '../../../../../backend/World/Places/Appearance.cs',
            ),
            'utf8',
        );
        const list = (name: string) =>
            [
                ...(
                    source.match(new RegExp(`${name} = \\{([^}]*)\\}`))?.[1] ??
                    ''
                ).matchAll(/"([^"]+)"/g),
            ].map((m) => m[1]);
        for (const [name, covered] of Object.entries(paletteCovers())) {
            const values = list(name);
            expect(values.length).toBeGreaterThan(0);
            expect(values.filter((v) => !covered.includes(v))).toEqual([]);
        }
    });
});

describe('moves', () => {
    it('lets the collarbone follow the raised arm while the resting side stays down', () => {
        const rest = poseTargets({ armL: [0, 0, 0], armR: [0, 0, 0] });
        const wave = poseTargets({ armL: [120, 20, 0], armR: [0, 0, 0] });
        expect(wave.q.get('clavicle_l')).not.toEqual(rest.q.get('clavicle_l'));
        expect(wave.q.get('clavicle_r')).toEqual(rest.q.get('clavicle_r'));
    });

    it('turn into clips', () => {
        const all = {
            ...MOVES,
            stand: standMove(),
            talk: talkMove({ spine: [10, 0, 0] }),
        };
        for (const [name, move] of Object.entries(all)) {
            const clip = moveClip(name, move, 0.7);
            expect(clip.duration).toBe(move.loop);
            for (const t of clip.tracks)
                expect(Array.from(t.values).every(Number.isFinite)).toBe(true);
        }
    });

    it('cover the poses the backend can set', () => {
        const source = readFileSync(
            resolve(__dirname, '../../../../../backend/World/Places/Poses.cs'),
            'utf8',
        );
        const poses = [
            ...source.matchAll(/public const string \w+ = "([a-z-]+)"/g),
        ].map((m) => m[1]);
        expect(poses).toContain('lean');
        for (const pose of poses) {
            if (pose === 'hold-hands') {
                expect(MOVES['hold-hands-l']).toBeTruthy();
                expect(MOVES['hold-hands-r']).toBeTruthy();
            } else expect(pose in MOVES || pose in clips, pose).toBe(true);
        }
    });
});
