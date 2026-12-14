import { describe, expect, it } from 'vitest';
import fixture from '../../api/bent-catalogue.mock.json';
import type { BentCatalogue } from '../../api/model';
import { buildName, buildOf, flip, pick, roll, settle } from './bent-build';

const catalogue = fixture as BentCatalogue;
const none = { bent: 'Unset', tack: 'Unset' } as const;

const dice = (...rolls: number[]) => {
    let at = 0;
    return () => rolls[at++ % rolls.length];
};

describe('picking a build on the pad', () => {
    it('takes the first pick as the bent and the second as the tack', () => {
        const first = pick(none, 'Schizo');
        expect(first).toEqual({ bent: 'Schizo', tack: 'Unset' });
        expect(pick(first, 'Empath')).toEqual({
            bent: 'Schizo',
            tack: 'Empath',
        });
    });

    it('swaps the tack for another pick and keeps the bent', () => {
        expect(pick({ bent: 'Schizo', tack: 'Empath' }, 'Autist')).toEqual({
            bent: 'Schizo',
            tack: 'Autist',
        });
    });

    it('drops the tack when it is picked again', () => {
        expect(pick({ bent: 'Schizo', tack: 'Empath' }, 'Empath')).toEqual({
            bent: 'Schizo',
            tack: 'Unset',
        });
    });

    it('drops the bent when it is picked again, and the tack moves up', () => {
        expect(pick({ bent: 'Schizo', tack: 'Empath' }, 'Schizo')).toEqual({
            bent: 'Empath',
            tack: 'Unset',
        });
        expect(pick({ bent: 'Schizo', tack: 'Unset' }, 'Schizo')).toEqual(none);
    });

    it('never keeps a tack without a bent or the same one twice', () => {
        expect(settle({ bent: 'Unset', tack: 'Empath' })).toEqual(none);
        expect(settle({ bent: 'Empath', tack: 'Empath' })).toEqual({
            bent: 'Empath',
            tack: 'Unset',
        });
    });

    it('flips the direction of a build, and leaves a solo one alone', () => {
        expect(flip({ bent: 'Autist', tack: 'Empath' })).toEqual({
            bent: 'Empath',
            tack: 'Autist',
        });
        expect(flip({ bent: 'Autist', tack: 'Unset' })).toEqual({
            bent: 'Autist',
            tack: 'Unset',
        });
    });
});

describe('the catalogue', () => {
    it('keeps the original leaning when a tack points the other way', () => {
        const pair = { bent: 'Empath', tack: 'Psycho' } as const;
        expect(buildOf(catalogue, pair)?.feeling).toBe(1);
        expect(buildOf(catalogue, flip(pair))?.feeling).toBe(-1);
        expect(buildOf(catalogue, pair)?.note).not.toBe(
            buildOf(catalogue, flip(pair))?.note,
        );
        expect(buildOf(catalogue, none)).toBeNull();
        expect(buildOf(null, { bent: 'Normie', tack: 'Unset' })).toBeNull();
    });

    it('rolls a build the way the cast draw does', () => {
        expect(roll(catalogue, [], dice(0, 0.9, 0))).toEqual({
            bent: 'Normie',
            tack: 'Empath',
        });
        expect(roll(catalogue, [], dice(0.999, 0.1))).toEqual({
            bent: 'Autist',
            tack: 'Unset',
        });
        const seen = new Set<string>();
        let seed = 7;
        const random = () => {
            seed = (seed * 16807) % 2147483647;
            return seed / 2147483647;
        };
        for (let i = 0; i < 400; i++) {
            const build = roll(catalogue, [], random);
            expect(build.bent).not.toBe('Unset');
            expect(build.tack).not.toBe(build.bent);
            seen.add(build.bent);
        }
        expect(seen.size).toBe(6);
    });

    it('divides the first draw weight by one plus the number already present', () => {
        const draw = (count: number, at: number) =>
            roll(catalogue, Array(count).fill('Normie'), dice(at, 0)).bent;
        expect(draw(0, 0.2)).toBe('Normie');
        expect(draw(1, 0.2)).toBe('Empath');
        expect(draw(2, 0.117)).toBe('Normie');
        expect(draw(2, 0.118)).toBe('Empath');
    });
});

describe('naming a build', () => {
    it('shows the leaning before what they taught themselves', () => {
        expect(buildName(none)).toBe('Not set');
        expect(buildName({ bent: 'Psycho', tack: 'Unset' })).toBe('Psycho');
        expect(buildName({ bent: 'Psycho', tack: 'Schizo' })).toBe(
            'Psycho → Schizo',
        );
    });
});
