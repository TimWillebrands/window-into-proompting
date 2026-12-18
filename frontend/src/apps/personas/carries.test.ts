import { describe, expect, it } from 'vitest';
import type { PersonaCarries } from '../../api/model';
import {
    type Carried,
    carriedOf,
    coversNoSore,
    knotOf,
    leavesSomeToTheWorld,
    lensOf,
    readBack,
} from './carries';

const NOTHING: Carried = { sore: '', cover: '', want: '', lens: '' };
const draft = (some: Partial<Carried>): Carried => ({ ...NOTHING, ...some });

const read: PersonaCarries = {
    knot: {
        sore: 'You let the 4:10 through on a signal you had not checked.',
        cover: 'You go over the timetable out loud.',
        want: 'You want someone to check your work and find it sound.',
    },
    lens: 'You see a room as a junction: who has right of way.',
    knotAuthored: false,
    lensAuthored: false,
    read: true,
};

describe('carriedOf', () => {
    it('is empty for a persona with nothing authored', () => {
        expect(carriedOf({})).toEqual(NOTHING);
        expect(carriedOf({ knot: null, lens: null })).toEqual(NOTHING);
    });

    it('takes the authored knot and lens', () => {
        expect(
            carriedOf({
                knot: { sore: 'You left.', cover: 'You joke.' },
                lens: 'You count exits.',
            }),
        ).toEqual({
            sore: 'You left.',
            cover: 'You joke.',
            want: '',
            lens: 'You count exits.',
        });
    });
});

describe('knotOf', () => {
    it('is no knot without a sore, whatever else is filled in', () => {
        expect(knotOf(NOTHING)).toBeNull();
        expect(knotOf(draft({ sore: '  \n ' }))).toBeNull();
        expect(
            knotOf(draft({ cover: 'You joke.', want: 'You want out.' })),
        ).toBeNull();
    });

    it('is the trimmed lines once there is a sore', () => {
        expect(knotOf(draft({ sore: ' You left. ' }))).toEqual({
            sore: 'You left.',
            cover: '',
            want: '',
        });
        expect(
            knotOf(
                draft({
                    sore: 'You left.',
                    cover: ' You joke.\n',
                    want: 'You want out.',
                }),
            ),
        ).toEqual({
            sore: 'You left.',
            cover: 'You joke.',
            want: 'You want out.',
        });
    });
});

describe('lensOf', () => {
    it('is null when empty and trimmed otherwise', () => {
        expect(lensOf(NOTHING)).toBeNull();
        expect(lensOf(draft({ lens: '   ' }))).toBeNull();
        expect(lensOf(draft({ lens: ' You count exits. ' }))).toBe(
            'You count exits.',
        );
    });
});

describe('coversNoSore', () => {
    it('holds when a cover or a want stands without a sore', () => {
        expect(coversNoSore(draft({ cover: 'You joke.' }))).toBe(true);
        expect(coversNoSore(draft({ want: 'You want out.' }))).toBe(true);
    });

    it('does not hold for an empty draft, a lens alone or a sore', () => {
        expect(coversNoSore(NOTHING)).toBe(false);
        expect(coversNoSore(draft({ lens: 'You count exits.' }))).toBe(false);
        expect(
            coversNoSore(draft({ sore: 'You left.', cover: 'You joke.' })),
        ).toBe(false);
    });
});

describe('leavesSomeToTheWorld', () => {
    it('holds until both a sore and a lens are written', () => {
        expect(leavesSomeToTheWorld(NOTHING)).toBe(true);
        expect(leavesSomeToTheWorld(draft({ sore: 'You left.' }))).toBe(true);
        expect(leavesSomeToTheWorld(draft({ lens: 'You count exits.' }))).toBe(
            true,
        );
        expect(
            leavesSomeToTheWorld(
                draft({ sore: 'You left.', lens: 'You count exits.' }),
            ),
        ).toBe(false);
    });
});

describe('readBack', () => {
    it('says nothing before the World has read the sheet', () => {
        expect(readBack(NOTHING, null)).toEqual({});
        expect(readBack(NOTHING, undefined)).toEqual({});
        expect(readBack(NOTHING, { ...read, read: false })).toEqual({});
    });

    it('reads every empty field back when nothing is authored', () => {
        expect(readBack(NOTHING, read)).toEqual({
            sore: `Read off the sheet: ${read.knot?.sore}`,
            cover: `Read off the sheet: ${read.knot?.cover}`,
            want: `Read off the sheet: ${read.knot?.want}`,
            lens: `Read off the sheet: ${read.lens}`,
        });
    });

    it('drops the whole knot once the draft has a sore', () => {
        expect(readBack(draft({ sore: 'You left.' }), read)).toEqual({
            lens: `Read off the sheet: ${read.lens}`,
        });
    });

    it('keeps the knot the World read while a cover stands without a sore', () => {
        expect(readBack(draft({ cover: 'You joke.' }), read)).toEqual({
            sore: `Read off the sheet: ${read.knot?.sore}`,
            want: `Read off the sheet: ${read.knot?.want}`,
            lens: `Read off the sheet: ${read.lens}`,
        });
    });

    it('drops the lens once the draft has one', () => {
        expect(readBack(draft({ lens: 'You count exits.' }), read).lens).toBe(
            undefined,
        );
    });

    it('does not read an authored knot or lens back as the World’s', () => {
        expect(
            readBack(NOTHING, {
                ...read,
                knotAuthored: true,
                lensAuthored: true,
            }),
        ).toEqual({});
    });

    it('says so when the sheet has nothing sore or no lens', () => {
        expect(readBack(NOTHING, { ...read, knot: null, lens: null })).toEqual({
            sore: 'The World found nothing sore on the sheet.',
            lens: 'The World found no lens on the sheet.',
        });
    });

    it('skips a line the World left empty', () => {
        expect(
            readBack(NOTHING, {
                ...read,
                knot: { sore: 'You left.', cover: '', want: '  ' },
            }),
        ).toEqual({
            sore: 'Read off the sheet: You left.',
            lens: `Read off the sheet: ${read.lens}`,
        });
    });
});
