import type { BenchLine } from '../../api/model/benchLine';
import type { BenchSummary } from '../../api/model/benchSummary';
import type { StintSummary } from '../../api/model/stintSummary';
import type { TicketDetail } from '../../api/model/ticketDetail';
import type { TicketEntrySummary } from '../../api/model/ticketEntrySummary';
import type { TicketSummary } from '../../api/model/ticketSummary';
import type { WorksOverview } from '../../api/model/worksOverview';

const now = Date.now();
export const ago = (minutes: number) => now - minutes * 60_000;
const DAY = 24 * 60;

export const ADA = 'persona-ada';
export const LINUS = 'persona-linus';
export const HEDY = 'persona-hedy';
export const CHANNEL = 'room-works';

export const stint = (over: Partial<StintSummary> = {}): StintSummary => ({
    id: 'stint-1',
    personaId: ADA,
    name: 'Ada',
    kind: 'build',
    ticket: 14,
    startedAt: ago(11),
    endedAt: null,
    outcome: null,
    commits: 0,
    files: 0,
    insertions: 0,
    deletions: 0,
    usd: 0,
    said: null,
    error: null,
    ...over,
});

export const ticket = (over: Partial<TicketSummary> = {}): TicketSummary => ({
    number: 14,
    kind: 'bug',
    title: 'The kettle goes cold while someone is still pouring',
    status: 'doing',
    assigneeId: ADA,
    assignee: 'Ada',
    reviewerId: null,
    reviewer: null,
    reporterId: HEDY,
    reporter: 'Hedy',
    issue: null,
    pr: null,
    prUrl: null,
    checks: null,
    conflicts: false,
    comments: 0,
    at: ago(3 * DAY),
    updatedAt: ago(11),
    usd: 0,
    asksTheOne: false,
    waitsFor: null,
    ...over,
});

const free = { assigneeId: null, assignee: null };
const linus = { assigneeId: LINUS, assignee: 'Linus' };
const pr = (n: number) => ({
    pr: n,
    prUrl: `https://github.com/example/world/pull/${n}`,
});

export const tickets: TicketSummary[] = [
    ticket({ comments: 2, usd: 0.31 }),
    ticket({
        ...free,
        number: 17,
        kind: 'feature',
        title: 'Let someone leave a note on a closed door',
        status: 'inbox',
        reporter: 'Grace',
        updatedAt: ago(42),
    }),
    ticket({
        ...free,
        number: 16,
        title: 'Two people sit down on the same chair in the library',
        status: 'inbox',
        updatedAt: ago(190),
    }),
    ticket({
        ...free,
        number: 15,
        kind: 'feature',
        title: 'Umbrellas for when it rains in the park',
        status: 'ready',
        reporter: 'the One',
        issue: 231,
        updatedAt: ago(5 * 60),
    }),
    ticket({
        ...free,
        number: 13,
        title: 'Letters to an old address go to the new one',
        status: 'ready',
        reporter: 'Linus',
        waitsFor: 12,
        updatedAt: ago(24),
    }),
    ticket({
        ...linus,
        ...pr(41),
        number: 12,
        title: 'A letter to someone who moved away never arrives',
        status: 'review',
        reviewerId: HEDY,
        reviewer: 'Hedy',
        checks: 'pending',
        updatedAt: ago(26),
    }),
    ticket({
        ...linus,
        ...pr(39),
        number: 9,
        kind: 'feature',
        title: 'The café remembers what you usually order',
        status: 'waiting',
        checks: 'passing',
        updatedAt: ago(90),
        usd: 0.84,
    }),
    ticket({
        ...pr(37),
        number: 7,
        kind: 'chore',
        title: 'Tidy up the places nobody has visited since spring',
        status: 'waiting',
        checks: 'failing',
        conflicts: true,
        updatedAt: ago(DAY + 60),
        usd: 0.2,
    }),
    ticket({
        number: 18,
        title: 'A cold kettle never gets warm again',
        status: 'waiting',
        asksTheOne: true,
        updatedAt: ago(33),
        usd: 0.12,
    }),
    ticket({
        ...linus,
        ...pr(36),
        number: 6,
        title: 'Lamps stay on in empty rooms',
        status: 'merged',
        checks: 'passing',
        updatedAt: ago(200),
    }),
    ticket({
        ...pr(33),
        number: 5,
        title: 'People greet each other twice at the bakery',
        status: 'live',
        updatedAt: ago(2 * DAY),
    }),
    ticket({
        ...pr(21),
        number: 3,
        title: 'The park bench could not be sat on',
        status: 'live',
        updatedAt: ago(20 * DAY),
    }),
    ticket({
        ...linus,
        ...pr(18),
        number: 2,
        kind: 'chore',
        title: 'Give every street its own sign',
        status: 'live',
        updatedAt: ago(31 * DAY),
    }),
    ticket({
        ...free,
        number: 4,
        kind: 'feature',
        title: 'A second moon',
        status: 'dropped',
        updatedAt: ago(4 * DAY),
    }),
];

export const benches: BenchSummary[] = [
    {
        personaId: LINUS,
        name: 'Linus',
        title: 'Cytheurgist',
        onShift: true,
        now: null,
        last: stint({
            id: 'stint-linus',
            personaId: LINUS,
            name: 'Linus',
            ticket: 12,
            startedAt: ago(54),
            endedAt: ago(26),
            outcome: 'handed-in',
            commits: 3,
            files: 5,
            insertions: 128,
            deletions: 31,
            usd: 0.22,
        }),
    },
    {
        personaId: HEDY,
        name: 'Hedy',
        title: 'Cytheurgist',
        onShift: false,
        now: null,
        last: null,
    },
    {
        personaId: ADA,
        name: 'Ada',
        title: 'Head of the workshop',
        onShift: true,
        now: stint(),
        last: null,
    },
];

export const overview = (over: Partial<WorksOverview> = {}): WorksOverview => ({
    enabled: true,
    up: true,
    companyId: 'company-works',
    name: 'The Works',
    mandate: 'Keeps this World running and makes it better.',
    model: 'kimi-k2.7-code',
    trouble: null,
    troubleSince: null,
    allowance: { usd: 1.37, capUsd: 3 },
    benches,
    tickets,
    signals: [
        {
            kind: 'lack',
            who: 'Hedy',
            what: 'hang a lantern in the tree by the pond',
            times: 1,
            at: ago(75),
        },
        {
            kind: 'failure',
            who: 'Ada, Linus',
            what: 'Their thought took longer than three minutes',
            times: 6,
            at: ago(20),
        },
    ],
    channelId: CHANNEL,
    ...over,
});

export const nobody: Partial<WorksOverview> = {
    benches: [],
    tickets: [],
    signals: [],
    channelId: null,
};

export const entry = (
    over: Partial<TicketEntrySummary>,
): TicketEntrySummary => ({
    at: ago(60),
    byId: ADA,
    by: 'Ada',
    kind: 'comment',
    text: 'I can make this happen every time.',
    ...over,
});

const early = stint({
    id: 'stint-early',
    startedAt: ago(DAY + 30),
    endedAt: ago(DAY + 6),
    outcome: 'out-of-time',
    commits: 2,
    files: 3,
    insertions: 44,
    deletions: 9,
    usd: 0.31,
    said: 'It cools on the clock, not on the pour. Next I want to see who holds the kettle while it tilts.',
});

export const inHand: TicketDetail = {
    ticket: tickets[0],
    body: 'I was pouring tea for four and by the third cup it was cold. The kettle had been on the table for less than a minute.\n\nIt happens every time there are more than two cups.',
    doneWhen: 'Pouring four cups in a row gives four hot cups.',
    branch: 'works/14-kettle',
    entries: [
        entry({
            at: ago(2 * DAY),
            by: 'Linus',
            byId: LINUS,
            kind: 'moved',
            text: 'inbox → ready: it happens to everyone who pours for more than two',
        }),
        entry({ at: ago(DAY + 31), kind: 'moved', text: 'took it' }),
        entry({
            at: ago(DAY + 6),
            kind: 'stint',
            text: '24 min at the bench, ran out of time, 2 commits, 3 files (+44 −9), $0.31.',
        }),
        entry({ at: ago(300) }),
        entry({
            at: ago(240),
            by: 'Hedy',
            byId: HEDY,
            text: 'Yes! Four cups does it. Bring biscuits when you test it.',
        }),
    ],
    stints: [early, stint()],
};

export const toMerge: TicketDetail = {
    ticket: tickets[5],
    body: 'When you come in every morning and ask for the same thing, they should know.',
    doneWhen: null,
    branch: 'works/9-usual-order',
    entries: [
        entry({
            at: ago(400),
            by: 'Linus',
            byId: LINUS,
            kind: 'handed-in',
            text: 'The café remembers your usual\n\nAfter three of the same orders the barista offers it first. You can still pick something else.',
        }),
        entry({
            at: ago(395),
            by: 'GitHub',
            byId: null,
            kind: 'pr',
            text: 'The checks pass.',
        }),
        entry({
            at: ago(90),
            kind: 'review',
            text: 'Approved. I tried it with someone who changes their mind; it copes.',
        }),
    ],
    stints: [
        stint({
            id: 'stint-usual',
            personaId: LINUS,
            name: 'Linus',
            ticket: 9,
            startedAt: ago(440),
            endedAt: ago(399),
            outcome: 'handed-in',
            commits: 4,
            files: 6,
            insertions: 210,
            deletions: 18,
            usd: 0.61,
        }),
        stint({
            id: 'stint-look',
            kind: 'review',
            ticket: 9,
            startedAt: ago(110),
            endedAt: ago(90),
            outcome: 'reviewed',
            usd: 0.23,
        }),
    ],
};

export const question: TicketDetail = {
    ...inHand,
    ticket: ticket({
        number: 18,
        title: 'A cold kettle never gets warm again',
        status: 'waiting',
        asksTheOne: true,
        usd: 0.12,
        updatedAt: ago(33),
    }),
    branch: null,
    entries: [
        entry({
            at: ago(33),
            kind: 'moved',
            text: 'put it down with a question for the One: should a cold kettle warm itself again on the stove?',
        }),
    ],
    stints: [
        stint({
            id: 'stint-lost',
            ticket: 18,
            startedAt: ago(95),
            outcome: 'unknown',
        }),
    ],
};

const said: [string, string][] = [
    ['status', 'Ada sits down at the bench with ticket #14.'],
    ['heard', 'You have the kettle in hand. Pick up where you left off.'],
    [
        'thought',
        'It cools by the clock. The pour takes longer with more cups, so the last ones come out cold.',
    ],
    ['tool', 'read backend/World/Places/Kettle.cs'],
    ['tool', 'edit backend/World/Places/Kettle.cs'],
    ['tool', 'bash dotnet test --filter Kettle'],
    ['failed', 'bash: 1 of 6 tests failed: a kettle nobody pours still cools'],
    ['say', 'Right, it still has to cool when it just stands there.'],
    ['tool', 'edit backend/World/Places/Kettle.cs'],
    ['say', 'Heat now drops with time on the table, not with cups poured.'],
];

export const lines = (stintId: string): BenchLine[] =>
    said.map(([kind, text], i) => ({
        n: i + 1,
        at: ago(11 - i),
        stint: stintId,
        kind,
        text,
    }));

const answer = (status: number, body?: unknown) =>
    new Response(body === undefined ? null : JSON.stringify(body), {
        status,
        headers: { 'content-type': 'application/json' },
    });

const refuse = (detail: string) =>
    answer(409, { title: 'Refused', status: 409, detail });

export function worksServer(start: WorksOverview) {
    let works = start;
    const details = new Map<string, TicketDetail>([
        ['14', inHand],
        ['9', toMerge],
        ['18', question],
    ]);
    const detailOf = (number: string) => {
        const known = details.get(number);
        if (known) return known;
        const t = works.tickets.find((x) => String(x.number) === number);
        return t
            ? {
                  ticket: t,
                  body: t.title,
                  doneWhen: null,
                  branch: null,
                  entries: [],
                  stints: [],
              }
            : undefined;
    };
    const keep = (detail: TicketDetail) => {
        const { number } = detail.ticket;
        details.set(String(number), detail);
        works = {
            ...works,
            tickets: [
                detail.ticket,
                ...works.tickets.filter((t) => t.number !== number),
            ],
        };
        return answer(200, detail);
    };
    const note = (
        detail: TicketDetail,
        kind: string,
        text: string,
        over: Partial<TicketSummary> = {},
        by = 'Grace',
    ) =>
        keep({
            ...detail,
            ticket: { ...detail.ticket, ...over, updatedAt: Date.now() },
            entries: [
                ...detail.entries,
                entry({ at: Date.now(), byId: null, by, kind, text }),
            ],
        });

    return (path: string, method: string, body: Record<string, string>) => {
        const [what, id, action] = path.split('/').filter(Boolean);
        if (!what) return answer(200, works);
        if (what === 'stints' && action === 'lines')
            return answer(200, lines(id));
        if (what === 'stints') {
            works = {
                ...works,
                benches: works.benches.map((b) =>
                    b.now?.id === id
                        ? {
                              ...b,
                              now: null,
                              last: {
                                  ...b.now,
                                  endedAt: Date.now(),
                                  outcome: 'stopped',
                              },
                          }
                        : b,
                ),
            };
            return answer(204);
        }
        if (method === 'POST' && !id) {
            const alike = works.tickets.find((t) => t.title === body.title);
            if (alike)
                return refuse(
                    `There's a ticket like it already: #${alike.number}.`,
                );
            return keep({
                ticket: ticket({
                    number: 100 + works.tickets.length,
                    title: body.title,
                    kind: body.kind,
                    status: 'inbox',
                    assigneeId: null,
                    assignee: null,
                    reporter: 'Grace',
                    at: Date.now(),
                    updatedAt: Date.now(),
                }),
                body: body.body,
                doneWhen: body.doneWhen,
                branch: null,
                entries: [],
                stints: [],
            });
        }
        const detail = detailOf(id);
        if (!detail) return answer(404, { title: 'Not Found', status: 404 });
        if (action === 'comments')
            return note(
                detail,
                'comment',
                body.text,
                detail.ticket.asksTheOne
                    ? { ...free, status: 'ready', asksTheOne: false }
                    : {},
                body.asTheOne ? 'the One' : 'Grace',
            );
        if (action !== 'move') return answer(200, detail);
        const taker = works.benches.find(
            (b) => b.personaId === body.assigneeId,
        );
        if (body.status === 'doing' && taker?.now)
            return refuse(
                `${taker.name} has #${taker.now.ticket} in hand already.`,
            );
        return note(
            detail,
            'moved',
            `${detail.ticket.status} → ${body.status}${taker ? `, for ${taker.name}` : ''}`,
            {
                status: body.status,
                assigneeId: taker?.personaId ?? null,
                assignee: taker?.name ?? null,
            },
        );
    };
}
