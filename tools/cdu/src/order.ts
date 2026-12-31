import type { Engineer, StintOrder, TicketInHand } from './types.ts';

const Id = /^[A-Za-z0-9-]{1,64}$/;
const Branch = /^works\/[A-Za-z0-9][A-Za-z0-9._-]{0,120}$/;
const MostMinutes = 24 * 60;

type Raw = Record<string, unknown>;

const isText = (value: unknown): value is string => typeof value === 'string' && value.trim().length > 0;
const isObject = (value: unknown): value is Raw => typeof value === 'object' && value !== null && !Array.isArray(value);
const isCount = (value: unknown): value is number => Number.isSafeInteger(value) && (value as number) > 0;
const isAmount = (value: unknown): value is number => typeof value === 'number' && Number.isFinite(value) && value > 0;
const isBranch = (value: unknown): value is string => typeof value === 'string' && Branch.test(value) && !value.includes('..') && !value.endsWith('.lock') && !value.endsWith('.');
const orNull = <T>(value: unknown, is: (value: unknown) => value is T): T | null | undefined => (value === null || value === undefined ? null : is(value) ? value : undefined);

function ticketIn(raw: unknown): TicketInHand | null {
    if (!isObject(raw) || !isCount(raw.number) || !isText(raw.title)) return null;
    const issue = orNull(raw.issue, isCount);
    const branch = orNull(raw.branch, isBranch);
    const pr = orNull(raw.pr, isCount);
    if (issue === undefined || branch === undefined || pr === undefined) return null;
    return { number: raw.number, title: raw.title, issue, branch, pr };
}

export function parseOrder(raw: Raw | null): StintOrder | string {
    if (!raw) return 'not a JSON object';
    for (const field of ['id', 'world'] as const) if (typeof raw[field] !== 'string' || !Id.test(raw[field])) return `${field} is not an id`;
    const engineer = isObject(raw.engineer) ? raw.engineer : {};
    if (typeof engineer.id !== 'string' || !Id.test(engineer.id) || !isText(engineer.name) || /[\r\n<>]/.test(engineer.name)) return 'engineer needs an id and a name';
    if (!isText(raw.identity)) return 'identity is missing';
    if (!isText(raw.brief)) return 'brief is missing';
    if (!Array.isArray(raw.colleagues) || !raw.colleagues.every(isText)) return 'colleagues is a list of names';
    if (!isAmount(raw.minutes) || raw.minutes > MostMinutes) return `minutes is more than 0 and at most ${MostMinutes}`;
    if (!isAmount(raw.usd)) return 'usd is more than 0';
    const base = {
        id: raw.id as string, world: raw.world as string, engineer: { id: engineer.id, name: engineer.name.trim() } satisfies Engineer,
        identity: raw.identity, brief: raw.brief, colleagues: raw.colleagues as string[], minutes: raw.minutes, usd: raw.usd,
    };
    if (raw.kind === 'sort' || raw.kind === 'look') return raw.ticket === null || raw.ticket === undefined ? { ...base, kind: raw.kind, ticket: null } : `a ${raw.kind} stint has no ticket`;
    if (raw.kind !== 'build' && raw.kind !== 'review') return 'kind is build, review, sort or look';
    const ticket = ticketIn(raw.ticket);
    return ticket ? { ...base, kind: raw.kind, ticket } : 'ticket needs a number and a title, and a branch under works/ if it has one';
}
