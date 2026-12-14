import { randomUUID } from 'node:crypto';
import { existsSync, readFileSync, renameSync, writeFileSync } from 'node:fs';
import type { Book } from './book.ts';
import type { Feed } from './feed.ts';
import type { Checks, Commit, Pr, Tide } from './tide.ts';
import { spoken, Transcript } from './transcript.ts';

export interface Speaker {
    id: string;
    name: string;
}

export type TurnKind = 'ask' | 'talk' | 'answer';

export interface Turn {
    id: string;
    from: Speaker;
    text: string;
    kind: TurnKind;
    model?: string;
    status: 'queued' | 'working' | 'done' | 'failed';
    at: number;
    doneAt?: number;
    reply?: string;
    asked?: boolean;
    commits: Commit[];
    usd?: number;
    error?: string;
}

export interface Mind {
    readonly model: string;
    think(text: string, onEvent: (event: Record<string, unknown>) => void, model?: string): Promise<string>;
    resoul?(soul: string): Promise<void>;
    startOver?(): Promise<void>;
}

export class CutOff extends Error {}

export const foldFailed = (event: Record<string, unknown>) =>
    event.type === 'compaction_end' && event.aborted !== true && typeof event.errorMessage === 'string';

export const refused = (error: string, model: string) => /^4(00|03|04|10)\b/.test(error) && error.includes(model);

export interface MindChoice {
    id: string;
    label: string;
    tier?: 'free' | 'small' | 'capable';
    in: number;
    out: number;
}

export interface Allowance {
    usd: number;
    capUsd: number;
}

export interface ResetEvent {
    pr: number;
    state: 'MERGED' | 'CLOSED';
    at: number;
}

export interface CduState {
    turns: Turn[];
    notes: string[];
    pr: number | null;
    seen: Pr | null;
    checked: { head: string; checks: Checks } | null;
    soul: string | null;
    resets: ResetEvent[];
}

export const emptyState = (): CduState => ({ turns: [], notes: [], pr: null, seen: null, checked: null, soul: null, resets: [] });

export class Store {
    readonly state: CduState;
    private readonly path?: string;

    constructor(path?: string) {
        this.path = path;
        this.state = path && existsSync(path) ? { ...emptyState(), ...JSON.parse(readFileSync(path, 'utf8')) } : emptyState();
    }

    save() {
        if (!this.path) return;
        writeFileSync(`${this.path}.tmp`, JSON.stringify(this.state));
        renameSync(`${this.path}.tmp`, this.path);
    }
}

const KeptTurns = 50;
const KeptResets = 10;
const MaxText = 4000;
const ToldLanded = 12;
const ToldSubject = 80;
const ToldLastSaid = 600;

const clip = (text: string, max: number) => (text.length > max ? `${text.slice(0, max)}…` : text);

export function asks(reply: string): boolean {
    const last = reply.trim().split(/\n\s*\n/).pop() ?? '';
    return last.includes('?');
}

export function landed(commits: Commit[]): string | null {
    if (commits.length === 0) return null;
    const told = commits.slice(-ToldLanded).reverse().map((c) => `"${clip(c.subject, ToldSubject)}"`);
    const more = commits.length > ToldLanded ? `; and ${commits.length - ToldLanded} more` : '';
    return `Others landed these on master, and your trunk has them now; any of them may already do something you promised: ${told.join('; ')}${more}.`;
}

export const emailOf = (who: Speaker) => `${who.name.toLowerCase().replace(/[^a-z0-9]+/g, '.').replace(/^\.|\.$/g, '') || 'someone'}@cytheurgists.proompting.party`;

export function startedOver(last: Turn | undefined): string {
    const woke = 'Your working memory filled up and could not be folded any more, so you woke with it empty. What you kept is in your Book; what you built is in git.';
    return last?.reply ? `${woke} The last thing you said was to ${last.from.name}: "${clip(last.reply, ToldLastSaid)}"` : woke;
}

export function compose(turn: Turn, notes: string[]): string {
    const does = { ask: 'asks you a question', talk: 'hands you work', answer: 'answers you' }[turn.kind];
    const said = `${turn.from.name}, a Cytheurgist, ${does}:\n\n${turn.text}`;
    return notes.length ? `${said}\n\nWhile you slept:\n${notes.map((n) => `- ${n}`).join('\n')}` : said;
}

export interface CduOptions {
    mind: Mind;
    tide: Tide;
    book: Book;
    lines: Feed;
    news: Feed;
    store: Store;
    allowance?: () => Promise<Allowance | null>;
    models?: MindChoice[];
    soulPath?: string;
    now?: () => number;
}

export class Cdu {
    readonly lines: Feed;
    readonly news: Feed;
    private readonly mind: Mind;
    private readonly tide: Tide;
    private readonly book: Book;
    private readonly store: Store;
    private readonly allowance: () => Promise<Allowance | null>;
    private models: MindChoice[];
    private readonly soulPath: string;
    private readonly now: () => number;
    private chain: Promise<unknown> = Promise.resolve();
    private waiting = 0;
    private current: Turn | null = null;
    private watching = false;

    constructor(options: CduOptions) {
        this.mind = options.mind;
        this.tide = options.tide;
        this.book = options.book;
        this.lines = options.lines;
        this.news = options.news;
        this.store = options.store;
        this.allowance = options.allowance ?? (async () => null);
        this.models = options.models ?? [];
        this.soulPath = options.soulPath ?? 'tools/cdu/soul/APPEND_SYSTEM.md';
        this.now = options.now ?? Date.now;
        for (const turn of this.state.turns.filter((t) => t.status === 'queued' || t.status === 'working')) {
            Object.assign(turn, { status: 'failed', error: 'the CDU restarted before it finished' });
        }
    }

    private get state() {
        return this.store.state;
    }

    private enqueue<T>(job: () => Promise<T>): Promise<T> {
        this.waiting++;
        const next = this.chain.then(job).finally(() => this.waiting--);
        this.chain = next.catch(() => {});
        return next;
    }

    idle(): Promise<void> {
        return this.chain.then(() => {});
    }

    talk(from: Speaker, text: string, kind: TurnKind = 'talk', model?: string): Turn {
        const known = this.models.length === 0 || this.models.some((m) => m.id === model);
        const turn: Turn = { id: randomUUID(), from, text: clip(text.trim(), MaxText), kind, status: 'queued', at: this.now(), commits: [], ...(model && known && { model }) };
        this.state.turns.push(turn);
        if (this.state.turns.length > KeptTurns) this.state.turns.splice(0, this.state.turns.length - KeptTurns);
        this.store.save();
        this.enqueue(() => this.run(turn)).catch(() => {});
        return turn;
    }

    turn(id: string): Turn | undefined {
        return this.state.turns.find((t) => t.id === id);
    }

    private async run(turn: Turn) {
        turn.status = 'working';
        this.current = turn;
        this.store.save();
        this.lines.push('heard', `${turn.from.name}: ${clip(turn.text, 400)}`, { turn: turn.id });
        const notes = this.state.notes.splice(0);
        const before = await this.tide.head().catch(() => null);
        const spent = await this.allowance().catch(() => null);
        const transcript = new Transcript(this.tide.repo);
        const line = (l: { kind: string; text: string }) => this.lines.push(l.kind, l.text, { turn: turn.id });
        let full = false;
        const feed = (event: Record<string, unknown>) => {
            if (foldFailed(event)) full = true;
            transcript.feed(event).forEach(line);
        };
        try {
            await this.tide.author(turn.from.name, emailOf(turn.from));
            const reply = await this.mind.think(compose(turn, notes), feed, turn.model).catch(async (error) => {
                transcript.flush().forEach(line);
                if (!(error instanceof CutOff) || !(await this.startOver(turn))) throw error;
                full = false;
                return this.mind.think(compose(turn, [...notes, startedOver(this.lastSaid())]), feed, turn.model);
            });
            transcript.flush().forEach(line);
            turn.reply = spoken(reply);
            turn.asked = asks(turn.reply);
            turn.status = 'done';
        } catch (error) {
            transcript.flush().forEach(line);
            this.state.notes.unshift(...notes);
            turn.status = 'failed';
            turn.error = String(error instanceof Error ? error.message : error).slice(0, 600);
            this.lines.push('failed', `fell over: ${turn.error}`, { turn: turn.id });
            if (turn.model && refused(turn.error, turn.model)) this.retire(turn.model, turn.id);
        }
        if (full && (await this.startOver(turn))) this.state.notes.push(startedOver(this.lastSaid()));
        if (before) turn.commits = await this.tide.since(before).catch(() => []);
        const after = await this.allowance().catch(() => null);
        if (spent && after) turn.usd = Math.max(0, after.usd - spent.usd);
        await this.book.keep(`after ${turn.from.name}: ${clip(turn.text.replace(/\s+/g, ' '), 60)}`).catch(() => false);
        turn.doneAt = this.now();
        this.current = null;
        this.store.save();
        this.news.push(turn.status === 'done' ? 'replied' : 'failed', turn.reply ?? turn.error ?? '', {
            turn: turn.id, to: turn.from, asked: turn.asked ?? false, commits: turn.commits.length, usd: turn.usd ?? null,
        });
    }

    private async startOver(turn: Turn): Promise<boolean> {
        if (!this.mind.startOver) return false;
        try {
            await this.mind.startOver();
        } catch (error) {
            this.lines.push('failed', `could not start over: ${String(error instanceof Error ? error.message : error).slice(0, 300)}`, { turn: turn.id });
            return false;
        }
        this.lines.push('status', 'its working memory was full and would not fold: it starts over with an empty head and its Book', { turn: turn.id });
        return true;
    }

    private lastSaid(): Turn | undefined {
        return [...this.state.turns].reverse().find((t) => t.status === 'done' && t.reply);
    }

    private retire(model: string, turnId: string) {
        if (this.models.length <= 1) return;
        this.models = this.models.filter((m) => m.id !== model);
        this.lines.push('status', `the mind ${model} would not wake, so it is off the list of minds`, { turn: turnId });
    }

    tideIn() {
        return this.enqueue(async () => {
            await this.settle();
            const result = await this.tide.in();
            if (result.kind === 'conflict') {
                this.state.notes.push(`The trunk didn't rebase cleanly on master at the start of the shift, so it's as you left it. Git said: ${result.detail}`);
                this.news.push('conflict', result.detail);
            } else {
                await this.tell(result.landed);
                this.news.push('rebased', `${result.ahead} commits ahead of master`, { ahead: result.ahead });
            }
            this.lines.push('status', result.kind === 'conflict' ? 'the tide came in; the trunk would not rebase' : `the tide came in: ${result.ahead} commits on the trunk`);
            await this.resoul();
            this.store.save();
            return result;
        });
    }

    tideOut() {
        return this.enqueue(async () => {
            const result = await this.tide.out();
            this.lines.push('status', result.kind === 'calm' ? 'the tide went out with nothing on the trunk' : `the tide went out: PR #${result.pr.number}`);
            if (result.kind !== 'calm') {
                this.state.seen = result.pr;
                this.state.notes.push(`Your trunk went out with the tide: PR #${result.pr.number}, ${result.commits.length} commits.`);
                this.news.push('pr', result.pr.title, { number: result.pr.number, url: result.pr.url, opened: result.kind === 'opened', commits: result.commits.length });
                this.store.save();
            }
            return result;
        });
    }

    watch() {
        if (this.watching) return Promise.resolve();
        this.watching = true;
        return this.enqueue(async () => {
            if (await this.settle()) return;
            const pr = await this.tide.look();
            this.state.seen = pr;
            const was = this.state.checked;
            if (pr && (pr.checks === 'passing' || pr.checks === 'failing') && (was?.head !== pr.head || was.checks !== pr.checks)) {
                this.state.checked = { head: pr.head, checks: pr.checks };
                if (pr.checks === 'failing') this.state.notes.push(`Checks are failing on PR #${pr.number}.`);
                this.news.push('checks', pr.checks, { number: pr.number, head: pr.head, url: pr.url });
            }
            this.store.save();
        }).finally(() => {
            this.watching = false;
        });
    }

    private async settle(): Promise<boolean> {
        const verdict = await this.tide.verdict();
        if (!verdict) return false;
        const { pr } = verdict;
        const fact = verdict.kind === 'merged'
            ? `The One merged PR #${pr.number} "${pr.title}". The trunk is master again.`
            : `The One closed PR #${pr.number} "${pr.title}" without merging. It's kept as ${verdict.tag}; the trunk is master again.`;
        await this.book.journal(fact).catch(() => {});
        this.state.notes.push(fact);
        await this.tell(verdict.landed);
        this.state.seen = null;
        this.state.checked = null;
        this.state.resets.push({ pr: pr.number, state: verdict.kind === 'merged' ? 'MERGED' : 'CLOSED', at: this.now() });
        this.state.resets.splice(0, Math.max(0, this.state.resets.length - KeptResets));
        this.news.push(verdict.kind, pr.title, { number: pr.number, url: pr.url, tag: verdict.tag ?? null });
        this.store.save();
        return true;
    }

    private async tell(commits: Commit[]) {
        const fact = landed(commits);
        if (!fact) return;
        await this.book.journal(fact).catch(() => {});
        this.state.notes.push(fact);
    }

    private async resoul() {
        const soul = await this.tide.show(this.soulPath);
        if (!soul || soul === this.state.soul) return;
        const first = this.state.soul === null;
        this.state.soul = soul;
        await this.mind.resoul?.(soul);
        if (!first) this.lines.push('status', 'its soul changed with the light from master');
    }

    async status() {
        const ahead = await this.tide.ahead().catch(() => null);
        const last = [...this.state.turns].reverse().find((t) => t.status === 'done' || t.status === 'failed');
        return {
            awake: this.current !== null,
            hearing: this.current ? this.current.from.name : null,
            queued: Math.max(0, this.waiting - (this.current ? 1 : 0)),
            model: this.mind.model,
            models: this.models,
            trunk: ahead && { head: await this.tide.head().catch(() => null), ahead },
            pr: this.state.seen,
            resets: this.store.state.resets,
            allowance: await this.allowance().catch(() => null),
            lines: this.lines.last,
            news: this.news.last,
            last: last ?? null,
        };
    }
}
