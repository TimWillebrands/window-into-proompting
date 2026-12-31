import type { ListViewGroup, Tone } from '@partytown/ui';
import type { BenchLine } from '../../api/model/benchLine';
import type { BenchSummary } from '../../api/model/benchSummary';
import type { SignalSummary } from '../../api/model/signalSummary';
import type { StintSummary } from '../../api/model/stintSummary';
import type { TicketEntrySummary } from '../../api/model/ticketEntrySummary';
import type { TicketSummary } from '../../api/model/ticketSummary';
import type { WorksAllowance } from '../../api/model/worksAllowance';
import type { WorksOverview } from '../../api/model/worksOverview';

export const STATUSES = [
    'inbox',
    'ready',
    'doing',
    'review',
    'waiting',
    'merged',
    'live',
    'dropped',
] as const;

export type Status = (typeof STATUSES)[number];

export const isStatus = (s: string): s is Status =>
    (STATUSES as readonly string[]).includes(s);

export const STATUS_WORDS: Record<Status, string> = {
    inbox: 'New',
    ready: 'Ready to pick up',
    doing: 'Being worked on',
    review: 'With a colleague for review',
    waiting: 'With the One, who merges and answers',
    merged: 'Merged, not live yet',
    live: 'Live',
    dropped: 'Dropped',
};

export const statusWord = (s: string) => (isStatus(s) ? STATUS_WORDS[s] : s);

export const standsAt = (
    t: Pick<TicketSummary, 'status' | 'asksTheOne' | 'waitsFor'>,
) =>
    t.waitsFor !== null
        ? `Waits for #${t.waitsFor}`
        : t.status !== 'waiting'
          ? statusWord(t.status)
          : t.asksTheOne
            ? 'With the One, for an answer'
            : 'With the One, who merges';

export const KIND_WORDS: Record<string, string> = {
    bug: 'Bug',
    feature: 'Feature',
    chore: 'Chore',
};

const DAY = 86_400_000;
const LIVE_FOR = 7 * DAY;
export const LIVE_BEFORE = 'live-before';
export const HELD_UP = 'held-up';

const OPEN: readonly string[] = [
    'inbox',
    'ready',
    'doing',
    'review',
    'waiting',
];

export const isOpen = (t: Pick<TicketSummary, 'status'>) =>
    OPEN.includes(t.status);

export const FOLDED_AT_FIRST: Readonly<Record<string, boolean>> = {
    [LIVE_BEFORE]: true,
    dropped: true,
};

export const ticketGroups = (
    folded: Readonly<Record<string, boolean>>,
): ListViewGroup[] =>
    STATUSES.flatMap((s) =>
        s === 'live'
            ? [
                  { id: 'live', title: 'Live this week' },
                  { id: LIVE_BEFORE, title: 'Live before that' },
              ]
            : s === 'ready'
              ? [
                    { id: s, title: STATUS_WORDS[s] },
                    { id: HELD_UP, title: 'Waiting for another ticket' },
                ]
              : [{ id: s, title: STATUS_WORDS[s] }],
    ).map((g) => ({ ...g, collapsed: folded[g.id] ?? false }));

export const groupOfTicket = (
    t: Pick<TicketSummary, 'status' | 'updatedAt' | 'waitsFor'>,
    now: number,
) =>
    t.waitsFor !== null
        ? HELD_UP
        : t.status === 'live' && now - Number(t.updatedAt) > LIVE_FOR
          ? LIVE_BEFORE
          : t.status;

export const newestFirst = (tickets: readonly TicketSummary[]) =>
    [...tickets].sort(
        (a, b) =>
            Number(b.updatedAt) - Number(a.updatedAt) ||
            Number(b.number) - Number(a.number),
    );

export interface Holder {
    id: string;
    name: string;
    reviews: boolean;
}

export function holderOf(
    t: Pick<
        TicketSummary,
        'status' | 'assigneeId' | 'assignee' | 'reviewerId' | 'reviewer'
    >,
): Holder | null {
    if (t.status === 'review' && t.reviewerId)
        return {
            id: t.reviewerId,
            name: t.reviewer ?? 'a colleague',
            reviews: true,
        };
    return t.assigneeId
        ? { id: t.assigneeId, name: t.assignee ?? 'someone', reviews: false }
        : null;
}

export const NOBODY = 'nobody';

export interface HolderFilter {
    id: string;
    name: string;
    open: number;
}

export function holderFilters(
    tickets: readonly TicketSummary[],
    benches: readonly Pick<BenchSummary, 'personaId' | 'name'>[],
): HolderFilter[] {
    const names = new Map(benches.map((b) => [b.personaId, b.name]));
    for (const t of tickets) {
        const has = holderOf(t);
        if (has && !names.has(has.id)) names.set(has.id, has.name);
    }
    const open = tickets.filter(isOpen);
    const count = (id: string) =>
        open.filter((t) => (holderOf(t)?.id ?? NOBODY) === id).length;
    return [
        ...[...names]
            .map(([id, name]) => ({ id, name, open: count(id) }))
            .sort((a, b) => a.name.localeCompare(b.name)),
        { id: NOBODY, name: 'Nobody', open: count(NOBODY) },
    ];
}

export const heldBy = (
    tickets: readonly TicketSummary[],
    who: string | null,
): TicketSummary[] =>
    who === null
        ? [...tickets]
        : tickets.filter((t) => (holderOf(t)?.id ?? NOBODY) === who);

export interface Move {
    status: Status;
    label: string;
    needsSomeone: boolean;
}

const MOVES: readonly Move[] = [
    { status: 'inbox', label: 'New', needsSomeone: false },
    { status: 'ready', label: 'Ready to pick up', needsSomeone: false },
    { status: 'doing', label: 'Hand it to…', needsSomeone: true },
    { status: 'dropped', label: 'Dropped', needsSomeone: false },
];

export const movesFor = (
    t: Pick<TicketSummary, 'status' | 'waitsFor'>,
): Move[] =>
    t.status === 'merged' || t.status === 'live'
        ? MOVES.filter((m) => m.status === 'ready')
        : t.waitsFor !== null
          ? MOVES.filter((m) => !m.needsSomeone)
          : MOVES.filter((m) => m.needsSomeone || m.status !== t.status);

export const takersFor = (
    t: Pick<TicketSummary, 'status' | 'assigneeId'>,
    benches: readonly BenchSummary[],
): BenchSummary[] =>
    benches.filter(
        (b) => !(t.status === 'doing' && t.assigneeId === b.personaId),
    );

export interface PrLine {
    tone: Tone;
    text: string;
    short: string;
}

export function prLine(
    t: Pick<
        TicketSummary,
        'status' | 'pr' | 'checks' | 'conflicts' | 'asksTheOne'
    >,
): PrLine | null {
    if (t.pr === null) return null;
    const pr = `PR #${t.pr}`;
    if (t.status === 'merged')
        return {
            tone: 'go',
            text: `${pr} is merged. It goes live with the next release.`,
            short: 'merged',
        };
    if (t.status === 'live')
        return { tone: 'go', text: `${pr} is merged and live.`, short: 'live' };
    if (t.status === 'dropped')
        return {
            tone: 'neutral',
            text: `${pr} belongs to this ticket, which was dropped.`,
            short: 'dropped',
        };
    if (t.conflicts && t.checks === 'failing')
        return {
            tone: 'danger',
            text: `${pr} can't be merged: it conflicts with master and its checks fail.`,
            short: 'conflicts, checks fail',
        };
    if (t.conflicts)
        return {
            tone: 'danger',
            text: `${pr} can't be merged: it conflicts with master.`,
            short: 'conflicts',
        };
    if (t.checks === 'failing')
        return {
            tone: 'danger',
            text: `${pr}: the checks fail.`,
            short: 'checks fail',
        };
    if (t.checks === 'pending')
        return {
            tone: 'caution',
            text: `${pr}: the checks are still running.`,
            short: 'checks running',
        };
    if (t.checks === 'passing')
        return t.status === 'waiting' && !t.asksTheOne
            ? {
                  tone: 'go',
                  text: `${pr} is ready to merge: the checks pass and nothing conflicts.`,
                  short: 'ready to merge',
              }
            : {
                  tone: 'neutral',
                  text: `${pr}: the checks pass.`,
                  short: 'checks pass',
              };
    return {
        tone: 'neutral',
        text: `${pr} has no checks yet.`,
        short: 'no checks yet',
    };
}

const ARROW = /^(\w+) → (\w+)/;

const quoted = (s: string) => `“${statusWord(s)}”`;

export function entryText(e: Pick<TicketEntrySummary, 'kind' | 'text'>) {
    if (e.kind !== 'moved') return e.text;
    return e.text.replace(ARROW, (whole, from: string, to: string) =>
        isStatus(from) && isStatus(to)
            ? `moved it from ${quoted(from)} to ${quoted(to)}`
            : whole,
    );
}

const SAID: Record<string, string> = {
    comment: 'said',
    'handed-in': 'handed in a pull request',
    review: 'reviewed it',
    word: 'wrote on the pull request',
};

export type Moment =
    | {
          type: 'said';
          at: number;
          key: string;
          entry: TicketEntrySummary;
          did: string;
      }
    | { type: 'stint'; at: number; key: string; stint: StintSummary }
    | { type: 'event'; at: number; key: string; entry: TicketEntrySummary };

export const isRunning = (s: Pick<StintSummary, 'endedAt' | 'outcome'>) =>
    s.endedAt === null && s.outcome === null;

const SAME_END = 5 * 60_000;

function withoutKnownStints(
    entries: readonly TicketEntrySummary[],
    stints: readonly StintSummary[],
): TicketEntrySummary[] {
    const told = new Set<TicketEntrySummary>();
    for (const s of stints) {
        if (s.endedAt === null) continue;
        const end = Number(s.endedAt);
        const gap = (e: TicketEntrySummary) => Math.abs(Number(e.at) - end);
        const closest = entries
            .filter(
                (e) =>
                    e.kind === 'stint' &&
                    e.byId === s.personaId &&
                    !told.has(e) &&
                    gap(e) <= SAME_END,
            )
            .sort((a, b) => gap(a) - gap(b))[0];
        if (closest) told.add(closest);
    }
    return entries.filter((e) => !told.has(e));
}

export function timeline(
    entries: readonly TicketEntrySummary[],
    stints: readonly StintSummary[],
): Moment[] {
    const kept: Moment[] = withoutKnownStints(entries, stints).map((entry) => {
        const at = Number(entry.at);
        const key = `e${entries.indexOf(entry)}`;
        const did = SAID[entry.kind];
        return did
            ? { type: 'said', at, key, entry, did }
            : { type: 'event', at, key, entry };
    });
    const sat: Moment[] = stints.map((stint) => ({
        type: 'stint',
        at: isRunning(stint)
            ? Number.POSITIVE_INFINITY
            : Number(stint.endedAt ?? stint.startedAt),
        key: stint.id,
        stint,
    }));
    return [...kept, ...sat].sort((a, b) => (a.at === b.at ? 0 : a.at - b.at));
}

export function mergeLines(
    held: readonly BenchLine[],
    incoming: readonly BenchLine[],
    stint: string,
): readonly BenchLine[] {
    const seen = new Set(held.map((l) => String(l.n)));
    const fresh = incoming.filter((l) => {
        const n = String(l.n);
        if (l.stint !== stint || seen.has(n)) return false;
        seen.add(n);
        return true;
    });
    return fresh.length === 0
        ? held
        : [...held, ...fresh].sort((a, b) => Number(a.n) - Number(b.n));
}

export function money(usd: number | string): string {
    const amount = Number(usd);
    return amount > 0 && amount < 0.01
        ? 'under $0.01'
        : `$${amount.toFixed(2)}`;
}

const many = (n: number | string, one: string) =>
    `${n} ${one}${Number(n) === 1 ? '' : 's'}`;

export const changedLine = (
    s: Pick<StintSummary, 'commits' | 'files' | 'insertions' | 'deletions'>,
): string | null =>
    Number(s.commits) === 0 && Number(s.files) === 0
        ? null
        : `${many(s.commits, 'commit')}, ${many(s.files, 'file')} (+${s.insertions} −${s.deletions})`;

export function stintDoing(s: Pick<StintSummary, 'kind' | 'ticket'>): string {
    if (s.kind === 'sort') return 'sorting what came in';
    if (s.kind === 'look') return 'finding something out';
    const it = s.ticket === null ? 'a ticket' : `#${s.ticket}`;
    return s.kind === 'review' ? `reviewing ${it}` : `working on ${it}`;
}

const OUTCOMES: Record<string, string> = {
    'handed-in': 'handed it in',
    reviewed: 'gave a verdict',
    sorted: 'sorted what came in',
    told: 'told the others what it was',
    'put-down': 'put it down',
    left: 'got up without finishing',
    'out-of-time': 'ran out of time',
    'out-of-money': 'ran out of allowance',
    stopped: 'was stopped',
    restarted: 'was cut off by a restart',
    failed: 'the bench broke down',
};

export const outcomeWord = (
    s: Pick<StintSummary, 'kind' | 'endedAt' | 'outcome'>,
) =>
    isRunning(s)
        ? null
        : s.kind === 'sort' && s.outcome === 'left'
          ? 'decided on nothing yet'
          : (OUTCOMES[s.outcome ?? ''] ?? 'nobody knows how it ended');

export function stintOnTicket(
    s: Pick<StintSummary, 'kind' | 'name' | 'endedAt' | 'outcome'>,
): string {
    const running = isRunning(s);
    if (s.kind === 'review')
        return running
            ? `${s.name} is reviewing it now`
            : `${s.name} went through it`;
    return running
        ? `${s.name} is working on it now`
        : `${s.name} worked on it`;
}

export const minutesAt = (
    s: Pick<StintSummary, 'startedAt' | 'endedAt'>,
    now: number,
) =>
    `${Math.max(1, Math.round((Number(s.endedAt ?? now) - Number(s.startedAt)) / 60_000))} min`;

export const stintLine = (s: StintSummary, now: number): string =>
    [
        s.endedAt === null && !isRunning(s)
            ? null
            : `${minutesAt(s, now)} at the bench`,
        outcomeWord(s),
        changedLine(s),
        s.endedAt === null && Number(s.usd) === 0 ? null : money(s.usd),
    ]
        .filter(Boolean)
        .join(' · ');

export const byPresence = (benches: readonly BenchSummary[]) =>
    [...benches].sort(
        (a, b) =>
            Number(!!b.now) - Number(!!a.now) ||
            Number(b.onShift) - Number(a.onShift) ||
            a.name.localeCompare(b.name),
    );

export const benchLine = (b: BenchSummary) =>
    b.now
        ? `At the bench, ${stintDoing(b.now)}`
        : b.onShift
          ? 'On shift, not at the bench'
          : 'Off shift';

export function sinceWhen(at: number, now: number): string {
    const then = new Date(at);
    const today = new Date(now);
    if (then.toDateString() === today.toDateString())
        return then.toLocaleTimeString('en-GB', {
            hour: '2-digit',
            minute: '2-digit',
        });
    return then.toLocaleDateString('en-GB', {
        day: 'numeric',
        month: 'short',
        year:
            then.getFullYear() === today.getFullYear() ? undefined : 'numeric',
    });
}

export interface WorksNotice {
    id: 'trouble' | 'unreachable' | 'nobody';
    tone: Tone;
    text: string;
}

export function noticesOf(
    works: Pick<WorksOverview, 'up' | 'trouble' | 'troubleSince' | 'benches'>,
    now: number,
): WorksNotice[] {
    const notices: WorksNotice[] = [];
    if (works.trouble)
        notices.push({
            id: 'trouble',
            tone: 'danger',
            text: `The benches are down${works.troubleSince === null ? '' : ` since ${sinceWhen(Number(works.troubleSince), now)}`}: ${works.trouble}`,
        });
    else if (!works.up)
        notices.push({
            id: 'unreachable',
            tone: 'caution',
            text: "The benches can't be reached right now. You can still file and discuss tickets, but nobody can sit down to work on them.",
        });
    if (works.benches.length === 0)
        notices.push({
            id: 'nobody',
            tone: 'neutral',
            text: 'Nobody works here yet, so nobody picks up tickets.',
        });
    return notices;
}

export const allowanceLine = (a: WorksAllowance) =>
    `${money(a.usd)} of ${money(a.capUsd)} spent today`;

export const allowanceTone = (a: WorksAllowance): Tone => {
    const share = Number(a.capUsd) > 0 ? Number(a.usd) / Number(a.capUsd) : 1;
    return share >= 1 ? 'danger' : share >= 0.8 ? 'caution' : 'neutral';
};

export const latestSignals = (signals: readonly SignalSummary[], most = 5) =>
    [...signals].sort((a, b) => Number(b.at) - Number(a.at)).slice(0, most);

export type ChannelState = 'none' | 'loading' | 'readable' | 'closed';

export function channelState(c: {
    channelId: string | null;
    said: number;
    listed: boolean | undefined;
    checking: boolean;
}): ChannelState {
    if (!c.channelId) return 'none';
    if (c.said > 0 || c.listed) return 'readable';
    return c.checking ? 'loading' : 'closed';
}

export type WorksPlace =
    | { page: 'tracker' }
    | { page: 'ticket'; id: string }
    | { page: 'benches'; id?: string }
    | { page: 'channel' };

export const placeFrom = (page?: string, id?: string): WorksPlace =>
    page === 'ticket' && id
        ? { page, id }
        : page === 'benches'
          ? { page, id }
          : page === 'channel'
            ? { page }
            : { page: 'tracker' };
