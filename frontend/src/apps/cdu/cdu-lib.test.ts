import { describe, expect, it } from 'vitest';
import type { CduExchangeSummary } from '../../api/model';
import {
    allowanceLine,
    exchangeWord,
    linePrefix,
    mergeLines,
    mindLine,
    money,
    prLine,
    resetLine,
    shortSha,
    verdictLine,
} from './cdu-lib';

const exchange = (over: Partial<CduExchangeSummary>): CduExchangeSummary => ({
    turnId: 't',
    speakerId: 'p',
    speakerName: 'Denise',
    kind: 'talk',
    text: 'hi',
    status: 'done',
    reply: 'ok',
    asked: false,
    answered: false,
    commits: 0,
    at: 0,
    doneAt: 1,
    model: null,
    ...over,
});

describe('mergeLines', () => {
    it('adds only lines it has not seen, in order', () => {
        const held = [{ n: 1, at: 0, kind: 'say', text: 'a' }];
        const merged = mergeLines(held, [
            { n: 3, at: 0, kind: 'tool', text: 'c' },
            { n: 1, at: 0, kind: 'say', text: 'a' },
            { n: 2, at: 0, kind: 'say', text: 'b' },
        ]);
        expect(merged.map((l) => l.n)).toEqual([1, 2, 3]);
    });

    it('keeps the same array when nothing is new', () => {
        const held = [{ n: 1, at: 0, kind: 'say', text: 'a' }];
        expect(mergeLines(held, held)).toBe(held);
    });
});

describe('words', () => {
    it('prefixes lines by kind', () => {
        expect(linePrefix('heard')).toBe('>');
        expect(linePrefix('say')).toBe('cdu>');
        expect(linePrefix('anything')).toBe('  ');
    });

    it('shows small money with more digits', () => {
        expect(money(0.0123)).toBe('$0.0123');
        expect(money(3)).toBe('$3.00');
    });

    it('reads the allowance as what is left', () => {
        expect(allowanceLine({ usd: 1.25, capUsd: 5 })).toBe(
            '$3.75 of $5.00 left today',
        );
        expect(allowanceLine(null)).toBe('allowance unreadable');
    });

    it('puts a PR in a few words', () => {
        expect(
            prLine({
                number: 3,
                url: 'u',
                title: 't',
                state: 'OPEN',
                checks: 'failing',
                conflicts: false,
            }),
        ).toBe('#3 open, checks fail');
        expect(
            prLine({
                number: 4,
                url: 'u',
                title: 't',
                state: 'MERGED',
                checks: 'none',
                conflicts: false,
            }),
        ).toBe('#4 merged, no checks yet');
        expect(
            prLine({
                number: 12,
                url: 'u',
                title: 't',
                state: 'OPEN',
                checks: 'passing',
                conflicts: true,
            }),
        ).toBe('#12 open, checks pass, conflicts with master');
    });

    it('says where an exchange stands', () => {
        expect(exchangeWord(exchange({ status: 'queued' }))).toBe(
            'waiting for it',
        );
        expect(exchangeWord(exchange({ status: 'failed' }))).toBe(
            'it fell silent',
        );
        expect(exchangeWord(exchange({ status: 'parked' }))).toBe(
            'parked: allowance spent',
        );
        expect(exchangeWord(exchange({ status: 'not-stored' }))).toBe(
            'done, but nothing stored',
        );
        expect(exchangeWord(exchange({ asked: true, commits: 2 }))).toBe(
            'it asked back, 2 commits',
        );
        expect(
            exchangeWord(exchange({ asked: true, answered: true, commits: 1 })),
        ).toBe('answered, 1 commit');
    });

    it('puts a mind on the ladder with its price', () => {
        expect(
            mindLine({
                id: 'beam-free',
                label: 'free preview',
                tier: 'free',
                in: 0,
                out: 0,
            }),
        ).toBe('beam-free · free · free');
        expect(
            mindLine({
                id: 'kimi-k2.7-code',
                label: 'coder',
                tier: 'capable',
                in: 0.95,
                out: 4,
            }),
        ).toBe('kimi-k2.7-code · capable · $0.9500/$4.00');
    });

    it('shortens a sha', () => {
        expect(shortSha('9f92336abcdef')).toBe('9f92336');
    });

    it('prints a reset timestamp in UTC', () => {
        expect(resetLine(1765050986000)).toBe('2025-12-06 19:56 UTC');
    });

    it('words the last verdict', () => {
        expect(
            verdictLine({ pr: 126, state: 'MERGED', at: 1765050986000 }),
        ).toBe('Last verdict: #126 merged, 2025-12-06 19:56 UTC');
        expect(verdictLine({ pr: 127, state: 'CLOSED', at: 0 })).toBe(
            'Last verdict: #127 closed without merging, 1970-01-01 00:00 UTC',
        );
    });
});
