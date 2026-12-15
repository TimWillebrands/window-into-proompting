import type { Anatomy } from './anatomy';
import type { Surface } from './nets';
import type { Field, Loft } from './sdf';
import { clamp } from './sdf';

export const PANELS = {
    front: [0, 0.5, 0.5, 0.5],
    back: [0.5, 0.5, 0.5, 0.5],
    armL: [0, 0.375, 1, 0.125],
    armR: [0, 0.25, 1, 0.125],
    legL: [0, 0.125, 1, 0.125],
    legR: [0, 0, 1, 0.125],
} as const;
export type Panel = keyof typeof PANELS;

export interface PanelFrame {
    y0: number;
    y1: number;
    length: number;
    circumference: number;
}

export function panelFrame(
    y0: number,
    y1: number,
    limb: Loft,
    ease: number,
): PanelFrame {
    const [u, v] = limb.radii(0.35);
    return {
        y0,
        y1,
        length: limb.length,
        circumference: Math.PI * (u + v + 2 * ease),
    };
}

export interface Unwrapped extends Surface {
    uvs: Float32Array;
}

const NAMES = Object.keys(PANELS) as Panel[];

export function unwrap(
    a: Anatomy,
    s: Surface,
    frame: PanelFrame,
    kind: 'top' | 'pants' | 'skirt' | 'legwear',
): Unwrapped {
    const n = s.positions.length / 3;
    const panel = new Uint8Array(n);
    const pu = new Float32Array(n);
    const pv = new Float32Array(n);
    const span = frame.y1 - frame.y0;
    for (let i = 0; i < n; i++) {
        const x = s.positions[i * 3];
        const y = s.positions[i * 3 + 1];
        const z = s.positions[i * 3 + 2];
        if (kind === 'top') {
            const arm = x > 0 ? a.armL : a.armR;
            const d = arm.d(x, y, z);
            if (arm.t > 0.04 && d < a.torso.d(x, y, z)) {
                panel[i] = x > 0 ? 2 : 3;
                pu[i] = clamp(arm.t, 0, 1);
                pv[i] = arm.angle / (Math.PI * 2) + 0.5;
                continue;
            }
        } else if (kind !== 'skirt') {
            const leg = x > 0 ? a.legL : a.legR;
            const d = leg.d(x, y, z);
            if (
                kind === 'legwear' ||
                (leg.t > 0.06 && d < a.torso.d(x, y, z) + 0.02)
            ) {
                panel[i] = x > 0 ? 4 : 5;
                pu[i] = clamp(leg.t, 0, 1);
                pv[i] = (leg.angle / (Math.PI * 2) + 1) % 1;
                continue;
            }
        }
        const front = z >= 0;
        panel[i] = front ? 0 : 1;
        pu[i] = clamp(0.5 + (front ? x : -x) / span, 0, 1);
        pv[i] = clamp((y - frame.y0) / span, 0, 1);
    }

    const seen = new Map<number, number>();
    const pos: number[] = [];
    const nrm: number[] = [];
    const uv: number[] = [];
    const indices = new Uint32Array(s.indices.length);
    for (let t = 0; t < s.indices.length; t += 3) {
        const tri = [s.indices[t], s.indices[t + 1], s.indices[t + 2]];
        const own =
            panel[tri[1]] === panel[tri[2]] ? panel[tri[1]] : panel[tri[0]];
        const rect = PANELS[NAMES[own]];
        const anchor = panel[tri[0]] === own ? tri[0] : tri[1];
        const wraps =
            own >= 2 &&
            Math.max(...tri.map((v) => pv[v])) -
                Math.min(...tri.map((v) => pv[v])) >
                0.5;
        for (let k = 0; k < 3; k++) {
            const v = tri[k];
            const key = v * NAMES.length * 2 + own + (wraps ? NAMES.length : 0);
            let out = seen.get(key);
            if (out === undefined) {
                out = pos.length / 3;
                seen.set(key, out);
                pos.push(
                    s.positions[v * 3],
                    s.positions[v * 3 + 1],
                    s.positions[v * 3 + 2],
                );
                nrm.push(
                    s.normals[v * 3],
                    s.normals[v * 3 + 1],
                    s.normals[v * 3 + 2],
                );
                const same = panel[v] === own;
                const u0 = pu[same ? v : anchor];
                const v0 = pv[same && !wraps ? v : anchor];
                uv.push(rect[0] + u0 * rect[2], rect[1] + v0 * rect[3]);
            }
            indices[t + k] = out;
        }
    }
    return {
        positions: new Float32Array(pos),
        normals: new Float32Array(nrm),
        indices,
        uvs: new Float32Array(uv),
    };
}

export function occlusion(
    s: Surface,
    field: Field,
    reach: number,
    crotchY: number,
): Float32Array {
    const n = s.positions.length / 3;
    const out = new Float32Array(n);
    for (let i = 0; i < n; i++) {
        const x = s.positions[i * 3];
        const y = s.positions[i * 3 + 1];
        const z = s.positions[i * 3 + 2];
        const nx = s.normals[i * 3];
        const ny = s.normals[i * 3 + 1];
        const nz = s.normals[i * 3 + 2];
        let shade = 0;
        for (const k of [0.5, 1]) {
            if (y < crotchY && (x + nx * reach * k) * x < 0) continue;
            const d = field(
                x + nx * reach * k,
                y + ny * reach * k,
                z + nz * reach * k,
            );
            shade += clamp(1 - d / (reach * k), 0, 1) * (k === 1 ? 0.6 : 0.4);
        }
        out[i] = shade;
    }
    return out;
}
