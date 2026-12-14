import { describe, expect, it } from 'vitest';
import fixture from '../../api/bent-catalogue.mock.json';
import type { BentCatalogue } from '../../api/model';
import {
    buildName,
    buildOf,
    flip,
    grow,
    type Leans,
    leaningsOf,
    leansOf,
    NO_LEANS,
    roll,
    SPOKES,
    sameLeans,
    settle,
    shapeOf,
    teach,
    usualLeans,
} from './bent-build';

const catalogue = fixture as BentCatalogue;
const floor = Number(catalogue.tackFloor);

const leans = (some: Partial<Leans>): Leans => ({ ...NO_LEANS, ...some });

const dice = (...rolls: number[]) => {
    let at = 0;
    return () => rolls[at++ % rolls.length];
};

describe('reading a shape', () => {
    it('takes the highest as the bent and a runner-up from the floor as the tack', () => {
        expect(
            shapeOf(catalogue, leans({ Autist: 70, Empath: 45 })),
        ).toMatchObject({
            bent: 'Autist',
            tack: 'Empath',
            strength: 70,
            name: 'Autist → Empath',
        });
        expect(
            shapeOf(catalogue, leans({ Autist: 70, Empath: floor - 5 })).tack,
        ).toBe('Unset');
        expect(
            shapeOf(catalogue, leans({ Autist: 70, Empath: floor })).tack,
        ).toBe('Empath');
    });

    it('is not set with nothing grown', () => {
        expect(shapeOf(catalogue, NO_LEANS)).toMatchObject({
            bent: 'Unset',
            tack: 'Unset',
            build: null,
            name: 'Not set',
        });
    });

    it('gives a tie to the one listed first, as the World does', () => {
        expect(
            shapeOf(catalogue, leans({ Psycho: 80, Empath: 80 })),
        ).toMatchObject({ bent: 'Empath', tack: 'Psycho' });
    });

    it('says how far they lean', () => {
        expect(shapeOf(catalogue, leans({ Normie: 30 })).name).toBe(
            'Kinda Normie',
        );
        expect(shapeOf(catalogue, leans({ Normie: 40 })).name).toBe('Normie');
        expect(shapeOf(catalogue, leans({ Normie: 90, Empath: 20 })).name).toBe(
            'Full-on Normie',
        );
        expect(shapeOf(catalogue, leans({ Autist: 90, Empath: 45 })).name).toBe(
            'Full-on Autist → Empath',
        );
    });

    it('wears a slight bent less', () => {
        const slight = shapeOf(catalogue, leans({ Schizo: 30 }));
        const plain = shapeOf(catalogue, leans({ Schizo: 70 }));
        expect(slight.degree?.degree).toBe('Kinda');
        expect(Number(slight.stamina)).toBeGreaterThan(Number(plain.stamina));
        expect(plain.stamina).toBe(Number(plain.build?.stamina));
    });

    it('finds a secret name for an exotic shape and none for a usual one', () => {
        expect(shapeOf(catalogue, leans({ Normie: 100 }))).toMatchObject({
            bent: 'Normie',
            name: 'NPC',
            secret: { name: 'NPC' },
        });
        expect(
            shapeOf(
                catalogue,
                leans({ Psycho: 80, Narcissist: 75, Autist: 90 }),
            ).name,
        ).toBe('Dark Triad');
        expect(
            shapeOf(catalogue, {
                Normie: 50,
                Empath: 45,
                Psycho: 60,
                Schizo: 40,
                Narcissist: 55,
                Autist: 50,
            }).name,
        ).toBe('Well-Adjusted');
        for (const secret of catalogue.secrets)
            expect(
                shapeOf(catalogue, leansOf(secret.atLeast) ?? NO_LEANS).name,
            ).toBe(secret.name);
        for (const build of catalogue.builds)
            expect(
                shapeOf(catalogue, usualLeans(catalogue, build)).secret,
            ).toBe(null);
    });

    it('reads a bent and tack without leanings as the usual shape', () => {
        for (const build of catalogue.builds) {
            const shape = shapeOf(catalogue, usualLeans(catalogue, build));
            expect(shape).toMatchObject({ bent: build.bent, tack: build.tack });
            expect(shape.name).toBe(buildName(build));
            expect(shape.build).toBe(build);
        }
        expect(
            usualLeans(catalogue, { bent: 'Unset', tack: 'Empath' }),
        ).toEqual(NO_LEANS);
    });
});

describe('changing a shape', () => {
    it('grows one leaning and leaves the rest', () => {
        expect(grow(leans({ Autist: 70 }), 'Empath', 45)).toEqual(
            leans({ Autist: 70, Empath: 45 }),
        );
    });

    it('flips the top two, and leaves a single leaning alone', () => {
        const flipped = flip(
            catalogue,
            leans({ Autist: 70, Empath: 45, Schizo: 10 }),
        );
        expect(flipped).toEqual(leans({ Autist: 45, Empath: 70, Schizo: 10 }));
        expect(shapeOf(catalogue, flipped)).toMatchObject({
            bent: 'Empath',
            tack: 'Autist',
        });
        const solo = leans({ Autist: 70, Empath: 10 });
        expect(flip(catalogue, solo)).toBe(solo);
    });

    it('teaches a tack without unseating the bent', () => {
        for (const start of [
            leans({ Autist: 70 }),
            leans({ Autist: 30 }),
            leans({ Autist: 5 }),
            leans({ Autist: 100, Schizo: 60 }),
            leans({ Autist: 40, Schizo: 35 }),
        ]) {
            const taught = teach(catalogue, start, 'Empath');
            expect(shapeOf(catalogue, taught)).toMatchObject({
                bent: 'Autist',
                tack: 'Empath',
            });
            expect(taught.Schizo).toBe(start.Schizo);
        }
        expect(teach(catalogue, leans({ Autist: 70 }), 'Empath').Empath).toBe(
            Number(catalogue.usualTack),
        );
        const own = leans({ Autist: 70 });
        expect(teach(catalogue, own, 'Autist')).toBe(own);
        expect(teach(catalogue, NO_LEANS, 'Empath')).toBe(NO_LEANS);
    });

    it('goes to the API and back, and nothing grown is nothing authored', () => {
        const held = leans({ Autist: 70, Empath: 45 });
        expect(leansOf(leaningsOf(held))).toEqual(held);
        expect(leaningsOf(NO_LEANS)).toBe(null);
        expect(leaningsOf(null)).toBe(null);
        expect(leansOf(null)).toBe(null);
        expect(leansOf({ normie: 0 })).toBe(null);
        expect(leansOf({ empath: '45' })).toEqual(leans({ Empath: 45 }));
        expect(sameLeans(held, { ...held })).toBe(true);
        expect(sameLeans(held, null)).toBe(false);
        expect(sameLeans(null, null)).toBe(true);
    });
});

describe('rolling', () => {
    it('always lands on a shape that reads as it was drawn', () => {
        let seed = 7;
        const random = () => {
            seed = (seed * 16807) % 2147483647;
            return (seed - 1) / 2147483646;
        };
        const names = new Set<string>();
        for (let i = 0; i < 500; i++) {
            const rolled = roll(catalogue, [], random);
            const shape = shapeOf(catalogue, rolled);
            expect(shape.bent).not.toBe('Unset');
            for (const kind of SPOKES) {
                expect(rolled[kind] % 5).toBe(0);
                expect(rolled[kind]).toBeGreaterThanOrEqual(0);
                expect(rolled[kind]).toBeLessThanOrEqual(Number(catalogue.max));
                if (kind !== shape.bent && kind !== shape.tack)
                    expect(rolled[kind]).toBeLessThan(floor);
            }
            if (shape.tack !== 'Unset')
                expect(rolled[shape.tack]).toBeLessThan(shape.strength);
            names.add(shape.degree?.degree ?? '');
        }
        expect(names).toEqual(new Set(['Kinda', 'Plain', 'FullOn']));
    });

    it('draws the bent first, then whether there is a tack, then how far', () => {
        const solo = roll(catalogue, [], dice(0, 0, 0.99, 0));
        expect(shapeOf(catalogue, solo)).toMatchObject({
            bent: 'Normie',
            tack: 'Unset',
            strength: 100,
        });
        const paired = roll(catalogue, [], dice(0.999, 0.9, 0, 0.5, 0));
        const shape = shapeOf(catalogue, paired);
        expect(shape.bent).toBe('Autist');
        expect(shape.tack).not.toBe('Unset');
    });

    it('thins out what the cast already has', () => {
        const count = (taken: Parameters<typeof roll>[1]) => {
            let seed = 11;
            const random = () => {
                seed = (seed * 16807) % 2147483647;
                return (seed - 1) / 2147483646;
            };
            let normies = 0;
            for (let i = 0; i < 400; i++)
                if (
                    shapeOf(catalogue, roll(catalogue, taken, random)).bent ===
                    'Normie'
                )
                    normies++;
            return normies;
        };
        expect(count(['Normie', 'Normie', 'Normie'])).toBeLessThan(count([]));
    });
});

describe('builds', () => {
    it('never keeps a tack without a bent or the same one twice', () => {
        expect(settle({ bent: 'Unset', tack: 'Empath' })).toEqual({
            bent: 'Unset',
            tack: 'Unset',
        });
        expect(settle({ bent: 'Empath', tack: 'Empath' })).toEqual({
            bent: 'Empath',
            tack: 'Unset',
        });
    });

    it('names a build and finds it in the catalogue', () => {
        expect(buildName({ bent: 'Unset', tack: 'Unset' })).toBe('Not set');
        expect(buildName({ bent: 'Schizo', tack: 'Unset' })).toBe('Schizo');
        expect(buildName({ bent: 'Schizo', tack: 'Empath' })).toBe(
            'Schizo → Empath',
        );
        expect(
            buildOf(catalogue, { bent: 'Schizo', tack: 'Empath' })?.grade,
        ).toBe('Harmonious');
        expect(buildOf(null, { bent: 'Schizo', tack: 'Empath' })).toBe(null);
    });
});
