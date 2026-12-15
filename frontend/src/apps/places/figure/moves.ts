import type { Hand, PoseDoc } from './pose';

export interface MoveDoc {
    loop: number;
    keys: ({ t: number } & PoseDoc)[];
}

const still = (pose: PoseDoc): MoveDoc => ({
    loop: 1,
    keys: [{ t: 0, ...pose }],
});

const hands = (h: Hand): Pick<PoseDoc, 'handL' | 'handR'> => ({
    handL: h,
    handR: h,
});

const STAND: PoseDoc = {
    spine: [3, 0, 0],
    head: [-7, 0, 0],
    armL: [3, 7, 0],
    armR: [3, 7, 0],
    elbowL: 14,
    elbowR: 14,
    legL: [1, 2.5],
    legR: [-1, 2.5],
    ...hands('relaxed'),
};

const sway = (p: PoseDoc, over: PoseDoc = {}): PoseDoc => ({ ...p, ...over });

export const standMove = (stance?: PoseDoc): MoveDoc => {
    const base: PoseDoc = {
        ...STAND,
        spine: [2, -3, 1.5],
        head: [-5, 3, -2],
        armL: [2, 6, 0],
        armR: [6, 8, 0],
        elbowL: 12,
        elbowR: 18,
        legL: [4, 3],
        kneeL: 6,
        ...stance,
    };
    const [lean = 3, turn = 0, tilt = 0] = base.spine ?? [];
    const [nod = 0, look = 0, cock = 0] = base.head ?? [];
    const breathe = (k: number) => ({
        spine: [lean + k, turn, tilt] as [number, number, number],
    });
    return {
        loop: 9,
        keys: [
            { t: 0, ...base, ...breathe(0), head: [nod, look, cock] },
            {
                t: 0.18,
                ...base,
                ...breathe(1.4),
                head: [nod + 1, look + 9, cock + 1],
            },
            { t: 0.36, ...base, ...breathe(0), head: [nod, look + 11, cock] },
            {
                t: 0.55,
                ...base,
                ...breathe(1.4),
                head: [nod - 1, look - 7, cock - 1],
            },
            {
                t: 0.75,
                ...base,
                ...breathe(0),
                head: [nod + 1, look - 5, cock],
            },
        ],
    };
};

export const talkMove = (stance?: PoseDoc): MoveDoc => {
    const base = { ...STAND, ...stance };
    const [nod = 0, look = 0, cock = 0] = base.head ?? [];
    return {
        loop: 3.2,
        keys: [
            {
                t: 0,
                ...base,
                head: [nod, look, cock],
                armR: [14, 12, -20],
                elbowR: 62,
                handR: 'open',
            },
            {
                t: 0.22,
                ...base,
                head: [nod + 5, look + 4, cock + 2],
                armR: [26, 18, -30],
                elbowR: 84,
                handR: 'open',
            },
            {
                t: 0.48,
                ...base,
                head: [nod - 1, look - 5, cock - 2],
                armL: [18, 14, -20],
                elbowL: 72,
                armR: [10, 10, -10],
                elbowR: 40,
                handL: 'open',
            },
            {
                t: 0.74,
                ...base,
                head: [nod + 4, look + 1, cock + 1],
                armL: [10, 10, -10],
                elbowL: 38,
                armR: [22, 14, -24],
                elbowR: 76,
                handR: 'open',
            },
        ],
    };
};

const PHONE: PoseDoc = sway(STAND, {
    armR: [46, 2, 22],
    elbowR: 104,
    head: [20, 0, 0],
    handR: 'grip',
    spine: [5, 0, 0],
});

export const MOVES: Record<string, MoveDoc> = {
    phone: still(PHONE),
    'sit-phone': still({
        spine: [10, 0, 0],
        armR: [50, 2, 22],
        elbowR: 108,
        armL: [34, 6, 0],
        elbowL: 56,
        head: [20, 0, 0],
        handR: 'grip',
        legL: [84, 0],
        legR: [84, 0],
        kneeL: 84,
        kneeR: 84,
    }),
    lean: still({
        spine: [14, 0, 0],
        armL: [58, 8, 0],
        armR: [58, 8, 0],
        elbowL: 52,
        elbowR: 52,
        head: [-8, 0, 0],
        legL: [2, 3],
        legR: [-8, 3],
        kneeR: 14,
    }),
    lounge: still({
        spine: [-26, 0, 0],
        legL: [70, 6],
        legR: [64, -4],
        kneeL: 14,
        kneeR: 24,
        armR: [152, 12, 0],
        elbowR: 128,
        armL: [18, 24, 0],
        elbowL: 12,
        head: [10, 0, 0],
    }),
    perch: {
        loop: 2.8,
        keys: [
            {
                t: 0,
                spine: [5, 0, 0],
                legL: [84, 2],
                legR: [84, 2],
                kneeL: 74,
                kneeR: 98,
                armL: [8, 18, 0],
                armR: [8, 18, 0],
                elbowL: 4,
                elbowR: 4,
                ...hands('grip'),
            },
            {
                t: 0.5,
                spine: [5, 0, 0],
                legL: [84, 2],
                legR: [84, 2],
                kneeL: 98,
                kneeR: 74,
                armL: [8, 18, 0],
                armR: [8, 18, 0],
                elbowL: 4,
                elbowR: 4,
                ...hands('grip'),
            },
        ],
    },
    'cross-legged': still({
        spine: [6, 0, 0],
        legL: [80, 48],
        legR: [80, 48],
        kneeL: 140,
        kneeR: 140,
        armL: [42, 6, 0],
        armR: [42, 6, 0],
        elbowL: 30,
        elbowR: 30,
        sink: 0.32,
    }),
    think: {
        loop: 5,
        keys: [
            {
                t: 0,
                armR: [46, 2, 18],
                elbowR: 136,
                armL: [30, 12, 34],
                elbowL: 82,
                head: [6, 12, 2],
                spine: [3, 0, 0],
                handR: 'relaxed',
            },
            {
                t: 0.5,
                armR: [46, 2, 18],
                elbowR: 132,
                armL: [30, 12, 34],
                elbowL: 84,
                head: [9, 8, 4],
                spine: [4, 0, 0],
                handR: 'relaxed',
            },
        ],
    },
    wave: {
        loop: 3.2,
        keys: [
            { t: 0, ...STAND },
            {
                t: 0.12,
                ...STAND,
                spine: [3, -10, 4],
                armR: [40, 72, 5],
                elbowR: 76,
                handR: 'open',
            },
            ...[0, 1, 2, 3, 4].map((i): MoveDoc['keys'][number] => ({
                t: 0.2 + i * 0.11,
                ...STAND,
                head: [-5, 8, 7],
                spine: [2, -8, 4],
                armR: [10, i % 2 ? 110 : 132, -72],
                elbowR: i % 2 ? 48 : 68,
                handR: 'open',
            })),
            { t: 0.78, ...STAND, armR: [22, 50, 12], elbowR: 46 },
            { t: 0.9, ...STAND },
        ],
    },
    strike: {
        loop: 5.2,
        keys: [
            { t: 0, ...STAND, head: [-6, 9, 2] },
            {
                t: 0.08,
                ...STAND,
                spine: [9, -14, 2],
                kneeL: 18,
                legL: [12, 5],
                sink: 0.015,
                elbowL: 70,
                elbowR: 55,
            },
            ...[0.16, 0.41].map((t): MoveDoc['keys'][number] => ({
                t,
                ...STAND,
                shift: 0.045,
                spine: [-6, 22, -9],
                head: [-4, -23, 14],
                armL: [7, 39, 78],
                elbowL: 93,
                armR: [60, 30, 25],
                elbowR: 94,
                handR: 'peace',
                legL: [1, 0],
                legR: [12, 13],
                kneeR: 22,
            })),
            {
                t: 0.49,
                ...STAND,
                spine: [4, 0, 0],
                head: [8, 4, 0],
                armL: [18, 42, 0],
                armR: [39, 45, 0],
                elbowR: 42,
            },
            ...[0.58, 0.87].map((t): MoveDoc['keys'][number] => ({
                t,
                ...STAND,
                shift: -0.045,
                spine: [-4, -21, 10],
                head: [-8, 20, -7],
                armR: [7, 39, 78],
                elbowR: 93,
                armL: [4, 143, 0],
                elbowL: 12,
                handL: 'horns',
                legL: [12, 13],
                legR: [1, 0],
                kneeL: 22,
            })),
        ],
    },
    cheer: {
        loop: 2.4,
        keys: [0, 1, 2, 3, 4, 5, 6, 7].map((i) => {
            const up = i % 2 === 1;
            const side = i < 4 ? 1 : -1;
            return {
                ...STAND,
                t: i / 8,
                spine: [up ? -6 : 8, side * 8, side * 5],
                head: [up ? -10 : -4, -side * 7, -side * 3],
                armL: [19, up ? 140 + side * 12 : 62, -62],
                armR: [19, up ? 140 - side * 12 : 62, -62],
                elbowL: up ? 15 : 90,
                elbowR: up ? 15 : 90,
                ...hands(i < 4 ? 'fist' : 'open'),
                legL: [up ? 0 : 14, 6],
                legR: [up ? 0 : 14, 6],
                kneeL: up ? 0 : 28,
                kneeR: up ? 0 : 28,
                sink: up ? 0 : 0.028,
            };
        }),
    },
    bow: {
        loop: 4,
        keys: [
            { t: 0, ...STAND },
            {
                t: 0.15,
                ...STAND,
                spine: [-5, 10, 0],
                armR: [20, 68, 0],
                armL: [25, 30, 0],
                elbowR: 28,
                handR: 'open',
            },
            ...[0.31, 0.53].map((t): MoveDoc['keys'][number] => ({
                t,
                ...STAND,
                spine: [55, -7, -5],
                head: [20, 0, 3],
                armR: [33, 10, 64],
                elbowR: 110,
                armL: [-48, 20, 0],
                elbowL: 15,
                legR: [14, 4],
                kneeR: 27,
                legL: [14, 4],
                kneeL: 27,
                sink: 0.03,
            })),
            {
                t: 0.72,
                ...STAND,
                head: [-9, 6, 4],
                armR: [32, 12, 60],
                elbowR: 115,
            },
            { t: 0.9, ...STAND },
        ],
    },
    hug: {
        loop: 3.6,
        keys: [-1, 1].map((k, i) => ({
            t: i / 2,
            spine: [6 + k, 0, 3 * k],
            head: [7 + k * 3, 26, 10],
            armL: [68, 22, 82],
            armR: [96, 21, 79],
            elbowL: 84 + k * 4,
            elbowR: 79 - k * 4,
            ...hands('open'),
        })),
    },
    'slow-dance': {
        loop: 4,
        keys: [0, 1, 0, -1].map((k, i) => ({
            t: i / 4,
            shift: k * 0.035,
            spine: [3, 10 * k, -5 * k],
            head: [-1, 12 - 7 * k, 6 * k],
            armL: [79, 29, 60],
            armR: [66, 23, 71],
            elbowL: 63,
            elbowR: 81,
            legL: [4, 5 - k * 3],
            legR: [4, 5 + k * 3],
            kneeL: 8,
            kneeR: 8,
        })),
    },
    'high-five': {
        loop: 3,
        keys: [
            { t: 0, ...STAND },
            {
                t: 0.19,
                ...STAND,
                spine: [6, -14, 3],
                armR: [22, 52, 48],
                elbowR: 100,
                handR: 'open',
                sink: 0.018,
                kneeR: 20,
                legR: [11, 4],
            },
            {
                t: 0.32,
                ...STAND,
                spine: [3, 14, 0],
                armR: [118, -8, 0],
                elbowR: 13,
                handR: 'open',
            },
            {
                t: 0.4,
                ...STAND,
                spine: [3, 14, 0],
                armR: [118, -8, 0],
                elbowR: 13,
                handR: 'open',
            },
            {
                t: 0.52,
                ...STAND,
                spine: [-5, -10, -3],
                armR: [83, 32, 14],
                elbowR: 50,
                handR: 'open',
            },
            { t: 0.72, ...STAND, head: [-4, 5, -4] },
        ],
    },
    'hold-hands-r': still({
        ...STAND,
        armR: [12, 32, 0],
        elbowR: 8,
        head: [0, -20, 0],
        handR: 'grip',
    }),
    'hold-hands-l': still({
        ...STAND,
        armL: [12, 32, 0],
        elbowL: 8,
        head: [0, 20, 0],
        handL: 'grip',
    }),
    lie: still({
        armL: [0, 16, 0],
        armR: [0, 16, 0],
        elbowL: 16,
        elbowR: 16,
        legL: [2, 4],
        legR: [2, 4],
        kneeL: 4,
        kneeR: 4,
        head: [6, 0, 0],
    }),
    sleep: still({
        armL: [0, 22, 0],
        armR: [150, 22, 0],
        elbowL: 18,
        elbowR: 110,
        legL: [14, 5],
        legR: [2, 3],
        kneeL: 22,
        head: [4, 16, 0],
    }),
};

export const SEATED = new Set(['lounge', 'perch', 'cross-legged']);
export const PAIRED = new Set(['hug', 'slow-dance', 'high-five', 'hold-hands']);
