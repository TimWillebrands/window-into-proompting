import { describe, expect, it } from 'vitest';
import type { BenchLine } from '../../api/model/benchLine';
import type { BenchSummary } from '../../api/model/benchSummary';
import { entry, stint, ticket, tickets } from './works.mock';
import {
    allowanceTone,
    byPresence,
    changedLine,
    channelState,
    entryText,
    groupOfTicket,
    HELD_UP,
    heldBy,
    holderFilters,
    holderOf,
    isRunning,
    LIVE_BEFORE,
    mergeLines,
    money,
    movesFor,
    NOBODY,
    newestFirst,
    noticesOf,
    outcomeWord,
    placeFrom,
    prLine,
    STATUSES,
    standsAt,
    stintLine,
    stintOnTicket,
    takersFor,
    ticketGroups,
    timeline,
} from './works-lib';

const DAY = 86_400_000;
const NOW = new Date(2026, 11, 30, 14, 0).getTime();

const bench = (over: Partial<BenchSummary>): BenchSummary => ({
    personaId: 'a',
    name: 'Ada',
    title: 'Cytheurgist',
    onShift: false,
    now: null,
    last: null,
    ...over,
});

describe('the tracker', () => {
    it('groups by status in the order work moves, old live tickets apart', () => {
        expect(ticketGroups({}).map((g) => g.id)).toEqual([
            'inbox',
            'ready',
            HELD_UP,
            'doing',
            'review',
            'waiting',
            'merged',
            'live',
            LIVE_BEFORE,
            'dropped',
        ]);
        const live = (days: number) =>
            groupOfTicket(
                ticket({ status: 'live', updatedAt: NOW - days * DAY }),
                NOW,
            );
        expect(live(2)).toBe('live');
        expect(live(8)).toBe(LIVE_BEFORE);
        expect(groupOfTicket(ticket({ status: 'waiting' }), NOW)).toBe(
            'waiting',
        );
        expect(
            groupOfTicket(ticket({ status: 'ready', waitsFor: 12 }), NOW),
        ).toBe(HELD_UP);
    });

    it('folds only what it is told to', () => {
        const folded = ticketGroups({ dropped: true, ready: false });
        expect(folded.filter((g) => g.collapsed).map((g) => g.id)).toEqual([
            'dropped',
        ]);
    });

    it('puts the last changed first, also when times come as strings', () => {
        const order = newestFirst([
            ticket({ number: 1, updatedAt: '900' }),
            ticket({ number: 2, updatedAt: '10000' }),
            ticket({ number: 3, updatedAt: 900 }),
        ]);
        expect(order.map((t) => t.number)).toEqual([2, 3, 1]);
    });

    it('says a ticket in review is with its reviewer', () => {
        const t = ticket({
            status: 'review',
            reviewerId: 'h',
            reviewer: 'Hedy',
        });
        expect(holderOf(t)).toEqual({ id: 'h', name: 'Hedy', reviews: true });
        expect(holderOf({ ...t, reviewerId: null })?.name).toBe('Ada');
        expect(holderOf({ ...t, status: 'waiting' })?.name).toBe('Ada');
        expect(holderOf(ticket({ assigneeId: null }))).toBeNull();
    });

    it('filters by who has it and counts only open tickets', () => {
        const filters = holderFilters(tickets, [
            { personaId: 'z', name: 'Zed' },
        ]);
        expect(filters.map((f) => [f.name, f.open])).toEqual([
            ['Ada', 3],
            ['Hedy', 1],
            ['Linus', 1],
            ['Zed', 0],
            ['Nobody', 4],
        ]);
        expect(heldBy(tickets, null)).toHaveLength(tickets.length);
        expect(heldBy(tickets, NOBODY).map((t) => t.number)).toEqual([
            17, 16, 15, 13, 4,
        ]);
    });
});

describe('moving a ticket', () => {
    const targets = (status: string) =>
        movesFor(ticket({ status })).map((m) => m.status);

    it('never offers what follows from the pull request', () => {
        for (const status of STATUSES)
            for (const to of targets(status))
                expect(['review', 'waiting', 'merged', 'live']).not.toContain(
                    to,
                );
    });

    it('leaves out where it stands, but can hand work to someone else', () => {
        expect(targets('inbox')).toEqual(['ready', 'doing', 'dropped']);
        expect(targets('doing')).toEqual([
            'inbox',
            'ready',
            'doing',
            'dropped',
        ]);
        expect(targets('dropped')).toEqual(['inbox', 'ready', 'doing']);
        expect(targets('live')).toEqual(['ready']);
    });

    it('does not offer it to who has it already', () => {
        const staff = [bench({}), bench({ personaId: 'b', name: 'Bo' })];
        const names = (status: string) =>
            takersFor({ status, assigneeId: 'a' }, staff).map((b) => b.name);
        expect(names('doing')).toEqual(['Bo']);
        expect(names('waiting')).toEqual(['Ada', 'Bo']);
    });
});

describe('the pull request', () => {
    const at = (over: Parameters<typeof ticket>[0]) =>
        prLine(
            ticket({ status: 'waiting', pr: 9, checks: 'passing', ...over }),
        );

    it('is ready only when checks pass, nothing conflicts and it waits', () => {
        expect(at({})).toMatchObject({ tone: 'go', short: 'ready to merge' });
        expect(at({ status: 'review' })?.tone).toBe('neutral');
        expect(at({ conflicts: true })?.tone).toBe('danger');
        expect(at({ checks: 'pending' })?.tone).toBe('caution');
        expect(at({ checks: 'none' })?.short).toBe('no checks yet');
        expect(at({ checks: null })?.short).toBe('no checks yet');
        expect(at({ checks: 'failing', conflicts: true })?.text).toBe(
            "PR #9 can't be merged: it conflicts with master and its checks fail.",
        );
    });

    it('stops worrying once it is merged', () => {
        expect(at({ status: 'merged', checks: 'failing' })?.tone).toBe('go');
        expect(at({ status: 'live', conflicts: true })?.short).toBe('live');
    });

    it('is absent without one, and never ready while a question is open', () => {
        expect(at({ pr: null })).toBeNull();
        expect(at({ asksTheOne: true })?.short).toBe('checks pass');
    });

    it('tells waiting for a merge from waiting for an answer', () => {
        const word = (status: string, asksTheOne: boolean) =>
            standsAt({ status, asksTheOne, waitsFor: null });
        expect(word('waiting', false)).toBe('With the One, who merges');
        expect(word('waiting', true)).toBe('With the One, for an answer');
        expect(word('ready', false)).toBe('Ready to pick up');
        expect(standsAt(ticket({ status: 'ready', waitsFor: 12 }))).toBe(
            'Waits for #12',
        );
    });
});

describe('the timeline', () => {
    const ended = stint({
        id: 's1',
        personaId: 'a',
        startedAt: 1_000_000,
        endedAt: 2_000_000,
        outcome: 'left',
    });
    const note = entry({
        kind: 'stint',
        byId: 'a',
        at: 2_000_400,
        text: '17 min',
    });

    it('shows a sitting once, not also as the line the World wrote', () => {
        const shown = timeline([note], [ended]);
        expect(shown.map((m) => m.type)).toEqual(['stint']);
    });

    it('keeps the line of a sitting it no longer has', () => {
        const old = entry({ ...note, at: 100 });
        const others = entry({ ...note, byId: 'b' });
        const shown = timeline([old, note, others], [ended]);
        expect(shown.map((m) => m.type)).toEqual(['event', 'stint', 'event']);
    });

    it('drops one line per sitting', () => {
        const again = { ...ended, id: 's2', endedAt: 2_060_000 };
        const line = { ...note, at: 2_060_000 };
        expect(timeline([note, line], [ended, again])).toHaveLength(2);
        expect(timeline([note, line], [ended])).toHaveLength(2);
    });

    it('runs oldest first, with who is at the bench now at the end', () => {
        const running = stint({ id: 's3', startedAt: 10, endedAt: null });
        const comment = entry({ at: '3000000' });
        const moved = entry({ at: 5, kind: 'moved', text: 'took it' });
        const shown = timeline([comment, moved], [running, ended]);
        expect(shown.map((m) => m.type)).toEqual([
            'event',
            'stint',
            'said',
            'stint',
        ]);
        expect(shown.at(-1)?.key).toBe('s3');
    });

    it('keeps the order of what happened at the same moment', () => {
        const a = entry({ at: 5, text: 'a' });
        const b = entry({ at: 5, text: 'b' });
        expect(
            timeline([a, b], []).map((m) => 'entry' in m && m.entry.text),
        ).toEqual(['a', 'b']);
    });

    it('puts a move into words and leaves other text alone', () => {
        const moved = (text: string) => entryText({ kind: 'moved', text });
        expect(moved('inbox → ready: it happens daily')).toBe(
            'moved it from “New” to “Ready to pick up”: it happens daily',
        );
        expect(moved('took it')).toBe('took it');
        expect(moved('here → there')).toBe('here → there');
        expect(entryText({ kind: 'comment', text: 'inbox → ready' })).toBe(
            'inbox → ready',
        );
    });
});

describe('a transcript', () => {
    const line = (n: number | string, over: Partial<BenchLine> = {}) => ({
        n,
        at: 0,
        stint: 's',
        kind: 'say',
        text: `line ${n}`,
        ...over,
    });
    const ns = (lines: readonly BenchLine[]) => lines.map((l) => Number(l.n));

    it('joins history and live lines once each, in order', () => {
        const live = mergeLines([], [line(9), line(11)], 's');
        const all = mergeLines(
            live,
            [line('2'), line('9'), line('10'), line('10')],
            's',
        );
        expect(ns(all)).toEqual([2, 9, 10, 11]);
    });

    it('takes only its own sitting', () => {
        expect(
            ns(mergeLines([], [line(1), line(2, { stint: 'x' })], 's')),
        ).toEqual([1]);
    });

    it('is the same list when nothing is new', () => {
        const held = [line(1)];
        expect(mergeLines(held, [line(1)], 's')).toBe(held);
    });
});

describe('a sitting', () => {
    it('says how it ended, what it changed and cost', () => {
        const done = stint({
            startedAt: 0,
            endedAt: 24 * 60_000,
            outcome: 'handed-in',
            commits: 1,
            files: 2,
            insertions: 44,
            deletions: 9,
            usd: 0.312,
        });
        expect(stintLine(done, NOW)).toBe(
            '24 min at the bench · handed it in · 1 commit, 2 files (+44 −9) · $0.31',
        );
        expect(stintLine(stint({ startedAt: NOW - 60_000 }), NOW)).toBe(
            '1 min at the bench',
        );
        const left = { endedAt: 1, outcome: 'left' };
        expect(outcomeWord(stint({ ...left, kind: 'build' }))).toBe(
            'got up without finishing',
        );
        expect(outcomeWord(stint({ ...left, kind: 'sort' }))).toBe(
            'decided on nothing yet',
        );
        expect(outcomeWord(stint({ endedAt: 1, outcome: 'unknown' }))).toBe(
            'nobody knows how it ended',
        );
        expect(changedLine(stint())).toBeNull();
    });

    it('is not still going when nobody knows how it ended', () => {
        const lost = stint({ id: 'lost', startedAt: 10, outcome: 'unknown' });
        expect(isRunning(lost)).toBe(false);
        expect(isRunning(stint())).toBe(true);
        expect(stintLine(lost, NOW)).toBe('nobody knows how it ended');
        expect(stintOnTicket(lost)).toBe('Ada worked on it');
        expect(
            timeline([entry({ at: 20 })], [lost]).map((m) => m.type),
        ).toEqual(['stint', 'said']);
    });

    it('is told from the ticket it is about', () => {
        expect(stintOnTicket(stint())).toBe('Ada is working on it now');
        expect(stintOnTicket(stint({ endedAt: 1 }))).toBe('Ada worked on it');
        expect(stintOnTicket(stint({ kind: 'review', endedAt: 1 }))).toBe(
            'Ada went through it',
        );
    });

    it('never calls a small amount nothing', () => {
        expect(money(0)).toBe('$0.00');
        expect(money(0.004)).toBe('under $0.01');
        expect(money('1.5')).toBe('$1.50');
    });
});

describe('what the window warns about', () => {
    const fine = {
        up: true,
        trouble: null,
        troubleSince: null,
        benches: [bench({})],
    };
    const texts = (over: Partial<Parameters<typeof noticesOf>[0]>) =>
        noticesOf({ ...fine, ...over }, NOW).map((n) => n.text);

    it('says since when the benches are down', () => {
        const at = (...d: [number, number, number, number, number]) =>
            texts({ trouble: '403 Ended', troubleSince: +new Date(...d) });
        expect(at(2026, 11, 15, 9, 5)).toEqual([
            'The benches are down since 15 Dec: 403 Ended',
        ]);
        expect(at(2026, 11, 30, 9, 5)).toEqual([
            'The benches are down since 09:05: 403 Ended',
        ]);
        expect(at(2025, 11, 15, 9, 5)).toEqual([
            'The benches are down since 15 Dec 2025: 403 Ended',
        ]);
        expect(texts({ trouble: '403 Ended' })).toEqual([
            'The benches are down: 403 Ended',
        ]);
    });

    it('names one reason, and is quiet when all is well', () => {
        expect(texts({})).toEqual([]);
        expect(texts({ up: false })).toHaveLength(1);
        expect(texts({ up: false, trouble: 'gone' })).toHaveLength(1);
        expect(noticesOf({ ...fine, benches: [] }, NOW)[0].id).toBe('nobody');
    });

    it('colours the allowance as it runs out', () => {
        const tone = (usd: number, capUsd = 3) =>
            allowanceTone({ usd, capUsd });
        expect([tone(1), tone(2.5), tone(3), tone(0, 0)]).toEqual([
            'neutral',
            'caution',
            'danger',
            'danger',
        ]);
    });
});

describe('the people', () => {
    it('come at the bench first, then on shift, then by name', () => {
        const order = byPresence([
            bench({ name: 'Zed' }),
            bench({ name: 'Bo', onShift: true }),
            bench({ name: 'Al' }),
            bench({ name: 'Cy', now: stint() }),
        ]);
        expect(order.map((b) => b.name)).toEqual(['Cy', 'Bo', 'Al', 'Zed']);
    });
});

describe('the team channel', () => {
    const state = (over: Partial<Parameters<typeof channelState>[0]>) =>
        channelState({
            channelId: 'c',
            said: 0,
            listed: undefined,
            checking: false,
            ...over,
        });

    it('is closed only once we know it is', () => {
        expect(state({ channelId: null })).toBe('none');
        expect(state({ checking: true })).toBe('loading');
        expect(state({})).toBe('closed');
        expect(state({ listed: true })).toBe('readable');
        expect(state({ said: 2, checking: true })).toBe('readable');
    });
});

describe('where the window stands', () => {
    it('falls back to the tracker', () => {
        expect(placeFrom()).toEqual({ page: 'tracker' });
        expect(placeFrom('ticket')).toEqual({ page: 'tracker' });
        expect(placeFrom('ticket', '4')).toEqual({ page: 'ticket', id: '4' });
        expect(placeFrom('nonsense', '4')).toEqual({ page: 'tracker' });
    });
});
