import { describe, expect, it } from 'vitest';
import { isGesture, lineParts, spoken } from './gestures';

describe('isGesture', () => {
    it.each([
        'sets the mug down without drinking from it',
        'looks away',
        'She folds her hands',
        'his hand goes back to the cup',
        'Takes off his glasses and rubs his eyes.',
        "Denise's hand goes back to the cup",
        '  turns the glass a quarter turn  ',
        'écarte les mains',
    ])('takes %j as something the body does', (inner) => {
        expect(isGesture(inner)).toBe(true);
    });

    it.each([
        'really',
        'Really',
        '',
        '   ',
        'Not tonight',
        'Takes off',
        'I told you so',
        "I'm not doing this",
        'I’ll be the judge',
        'My own brother did',
        'We had a deal',
        'You always do this',
        'Your call, not mine',
        'No way she said that',
        'Not in this house',
        'Never in my life',
        'So much for that',
        'Very funny, the both of you',
        'Really not the time',
        'NEVER in my life',
    ])('leaves %j as emphasis', (inner) => {
        expect(isGesture(inner)).toBe(false);
    });

    it('leaves short lowercase emphasis alone, and takes a longer span as the body', () => {
        expect(isGesture('so done')).toBe(false);
        expect(isGesture('really tired')).toBe(false);
        expect(isGesture('my own brother')).toBe(false);
        expect(isGesture('my hands shake a little')).toBe(true);
    });

    it('needs whitespace after a third-person or first-person word', () => {
        expect(isGesture('Her hands')).toBe(true);
        expect(isGesture('Hers now')).toBe(false);
        expect(isGesture('Nothing moves here')).toBe(true);
        expect(isGesture('Sofia looks up')).toBe(true);
    });

    it('counts words by spaces only', () => {
        expect(isGesture('Takes\toff\this glasses')).toBe(false);
    });
});

describe('spoken', () => {
    it.each([
        ['*sets the glass down* Fine.', 'Fine.'],
        [
            "*Takes off his glasses and rubs his eyes.* Don't, Denise.",
            "Don't, Denise.",
        ],
        ["I *really* don't know.", "I *really* don't know."],
        ['*I told you so*', '*I told you so*'],
        ['*turns the glass a quarter turn*', ''],
    ])('reads %j as %j', (raw, expected) => {
        expect(spoken(raw)).toBe(expected);
    });

    it('drops a gesture on its own line', () => {
        expect(
            spoken(
                "*sets the mug down without drinking from it*\nDon't. Not tonight.",
            ),
        ).toBe("Don't. Not tonight.");
    });

    it('keeps short emphasis next to a gesture', () => {
        expect(spoken('*sets the glass down* I am *so done* with this.')).toBe(
            'I am *so done* with this.',
        );
    });

    it('drops gestures before, between and after the words', () => {
        expect(spoken('*looks up* One. *sits down* Two. *stands again*')).toBe(
            'One. Two.',
        );
    });

    it('keeps bold and unclosed asterisks', () => {
        expect(spoken('**sets the glass down** Fine.')).toBe(
            '**sets the glass down** Fine.',
        );
        expect(spoken('*sets the glass down Fine.')).toBe(
            '*sets the glass down Fine.',
        );
    });

    it('does not read a span across a line break', () => {
        expect(spoken('*sets the glass\ndown* Fine.')).toBe(
            '*sets the glass\ndown* Fine.',
        );
    });

    it('is empty for nothing', () => {
        expect(spoken(null)).toBe('');
        expect(spoken(undefined)).toBe('');
        expect(spoken('   ')).toBe('');
    });
});

describe('lineParts', () => {
    it('splits a gesture on its own line from what is said', () => {
        expect(
            lineParts(
                "*sets the mug down without drinking from it*\nDon't. Not tonight.",
            ),
        ).toEqual([
            {
                kind: 'gesture',
                text: 'sets the mug down without drinking from it',
            },
            { kind: 'said', text: "\nDon't. Not tonight." },
        ]);
    });

    it('splits gestures inside the words', () => {
        expect(lineParts('Fine. *sets the glass down* Whatever.')).toEqual([
            { kind: 'said', text: 'Fine. ' },
            { kind: 'gesture', text: 'sets the glass down' },
            { kind: 'said', text: ' Whatever.' },
        ]);
    });

    it('keeps emphasis in what is said, asterisks and all', () => {
        expect(lineParts("I *really* don't know.")).toEqual([
            { kind: 'said', text: "I *really* don't know." },
        ]);
        expect(lineParts('*I told you so* *looks away*')).toEqual([
            { kind: 'said', text: '*I told you so* ' },
            { kind: 'gesture', text: 'looks away' },
        ]);
    });

    it('is a lone gesture when nothing is said', () => {
        expect(lineParts('* turns the glass a quarter turn *')).toEqual([
            { kind: 'gesture', text: 'turns the glass a quarter turn' },
        ]);
    });

    it('has no parts for nothing', () => {
        expect(lineParts('')).toEqual([]);
        expect(lineParts(null)).toEqual([]);
    });

    it('says the same as spoken once the gestures are left out', () => {
        const line = '*looks up* One. *sits down*\nTwo. I *really* mean it.';
        const said = lineParts(line)
            .filter((part) => part.kind === 'said')
            .map((part) => part.text)
            .join(' ');
        expect(said.replace(/\s{2,}/g, ' ').trim()).toBe(spoken(line));
    });
});
