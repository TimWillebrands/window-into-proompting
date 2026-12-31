import { mkdirSync } from 'node:fs';
import path from 'node:path';
import { Calls } from './calls.ts';
import type { Config } from './config.ts';
import { clear, messageOf, sweep, userNamed } from './exec.ts';
import { type Entry, Feed } from './feed.ts';
import { GitHub } from './github.ts';
import { cloneFor, type House, markOf } from './house.ts';
import { Hub } from './hub.ts';
import { Counter } from './mcp.ts';
import { Pulse, type TabReading } from './pulse.ts';
import { keepWork, Sitting } from './sitting.ts';
import { Store, type TicketRecord } from './store.ts';
import type { Stint, StintOrder, TicketInHand } from './types.ts';
import { Watch } from './watch.ts';

const KeptNews = 5000;
const KeptLines = 20_000;
const MaxSlug = 40;

export type Refusal = 'busy' | 'full' | 'spent' | 'trouble';
export type Taken = { status: 200 | 202; stint: Stint } | { status: 409; error: string; code: Refusal } | { status: 400; error: string };

export interface FeedQuery {
    world: string;
    news: number;
    lines: number;
    waitMs: number;
    running: string | null;
}

export function slugOf(title: string): string {
    const slug = title.normalize('NFKD').replace(/\p{M}/gu, '').toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '');
    if (slug.length <= MaxSlug) return slug || 'ticket';
    return slug.slice(0, MaxSlug + 1).replace(/-[^-]*$/, '').slice(0, MaxSlug);
}

const refuse = (code: Refusal, error: string): Taken => ({ status: 409, code, error });

export class Works {
    private readonly house: House;
    private readonly watch: Watch;
    private readonly sittings = new Map<string, Sitting | null>();
    private readonly considering = new Map<string, Promise<Taken>>();
    private allowance: { at: number; tab: TabReading | null } = { at: 0, tab: null };

    private constructor(house: House) {
        this.house = house;
        this.watch = new Watch(house);
    }

    static async open(config: Config): Promise<Works> {
        const at = (...parts: string[]) => path.join(config.home, ...parts);
        for (const dir of ['benches', 'conf']) mkdirSync(at(dir), { recursive: true });
        mkdirSync(at('works'), { recursive: true, mode: 0o700 });
        const user = await userNamed(config.benchUser);
        await sweep(markOf(config), user);
        clear(user);
        const store = new Store(at('works', 'state.json'));
        const news = new Feed(at('works', 'news.jsonl'), KeptNews);
        const lines = new Feed(at('works', 'lines.jsonl'), KeptLines);
        const hub = new Hub({ dir: at('hub.git'), scratch: at('works', 'bundles'), origin: config.origin, base: config.base });
        await hub.ensure();
        const counter = new Counter();
        await counter.listen();
        const pulse = new Pulse({
            meterUrl: config.meterUrl,
            tab: config.meterTab,
            everyMs: config.probeMs,
            trouble: store.state.trouble,
            onChange: (trouble) => {
                const was = store.state.trouble;
                store.state.trouble = trouble;
                store.save();
                if (trouble) news.push('trouble', trouble.text, { status: trouble.status, text: trouble.text });
                else if (was) news.push('back', 'the model answers again', {});
            },
        });
        const works = new Works({ config, user, store, news, lines, hub, github: new GitHub(config.githubRepo, config.home), pulse, counter, calls: new Calls(news, config.callMs) });
        await works.recover();
        works.watch.start();
        return works;
    }

    async close() {
        this.watch.stop();
        this.house.pulse.close();
        this.house.counter.close();
        await sweep(markOf(this.house.config), this.house.user);
        clear(this.house.user);
    }

    take(order: StintOrder): Promise<Taken> {
        const known = this.house.store.stint(order.id);
        if (known) return Promise.resolve({ status: 200, stint: known });
        const considering = this.considering.get(order.id);
        if (considering) return considering.then((taken) => (taken.status === 202 ? { ...taken, status: 200 } : taken));
        const taken = this.consider(order).finally(() => this.considering.delete(order.id));
        this.considering.set(order.id, taken);
        return taken;
    }

    async say(id: string, from: string, text: string): Promise<202 | 404 | 409> {
        const stint = this.house.store.stint(id);
        if (!stint) return 404;
        const sitting = this.sitting(stint);
        if (!sitting?.open) return 409;
        await sitting.say(from, text);
        return 202;
    }

    stop(id: string): 202 | 404 {
        const stint = this.house.store.stint(id);
        if (!stint) return 404;
        this.sitting(stint)?.stop();
        return 202;
    }

    answer(id: string, text: string, refused: boolean) {
        return this.house.calls.answer(id, text, refused);
    }

    linesOf(stint: string, after: number): Entry[] {
        return this.house.lines.after(after, (e) => e.data?.stint === stint).entries;
    }

    async status() {
        const { store, pulse } = this.house;
        const tab = await this.tab();
        return {
            model: pulse.model?.id ?? '',
            benches: store.state.engineers.map((e) => ({ ...e, stint: this.sittings.get(e.id)?.stint ?? null })),
            allowance: tab && { usd: tab.usd, capUsd: tab.capUsd },
            trouble: pulse.trouble,
        };
    }

    async feed(query: FeedQuery, gone: AbortSignal) {
        const { news, lines } = this.house;
        const mine = (e: Entry) => e.world === undefined || e.world === query.world;
        const fromNow = query.lines < 0;
        if (query.running) this.watch.runs(query.world, query.running);
        const read = () => {
            const told = news.after(query.news, mine);
            const shown = fromNow ? { entries: [], last: lines.last } : lines.after(query.lines, mine);
            return { news: told.entries, lines: shown.entries, last: { news: told.last, lines: shown.last } };
        };
        const first = read();
        if (fromNow || query.waitMs <= 0 || first.news.length > 0 || first.lines.length > 0) return first;
        return new Promise<ReturnType<typeof read>>((done) => {
            const finish = () => {
                clearTimeout(timer);
                for (const quit of quits) quit();
                gone.removeEventListener('abort', finish);
                done(read());
            };
            const look = () => {
                const now = read();
                if (now.news.length > 0 || now.lines.length > 0) finish();
            };
            const timer = setTimeout(finish, query.waitMs);
            const quits = [news.listen(look), lines.listen(look)];
            gone.addEventListener('abort', finish);
        });
    }

    private sitting(stint: Stint): Sitting | null {
        const sitting = this.sittings.get(stint.engineer.id);
        return sitting?.stint.id === stint.id ? sitting : null;
    }

    private async tab(): Promise<TabReading | null> {
        if (Date.now() - this.allowance.at > 5000) this.allowance = { at: Date.now(), tab: await this.house.pulse.tab().catch(() => null) };
        return this.allowance.tab;
    }

    private async consider(order: StintOrder): Promise<Taken> {
        const { pulse, config } = this.house;
        await pulse.ready;
        if (pulse.trouble) return refuse('trouble', pulse.trouble.text);
        const { engineer } = order;
        if (this.sittings.has(engineer.id)) return refuse('busy', `${engineer.name} is at the bench already`);
        if (this.sittings.size >= config.benches) return refuse('full', `all ${config.benches} benches are taken`);
        this.sittings.set(engineer.id, null);
        try {
            await pulse.learn().catch(() => {});
            const tab = await pulse.tab().catch(() => null);
            if (!tab) return this.free(engineer.id, refuse('trouble', "the Meter doesn't answer"));
            if (tab.usd >= tab.capUsd) return this.free(engineer.id, refuse('spent', "today's allowance is spent"));
            const ticket = order.ticket && (await this.ticketFor(order, order.ticket));
            if (typeof ticket === 'string') return this.free(engineer.id, { status: 400, error: ticket });
            return { status: 202, stint: this.begin(order, ticket) };
        } catch (error) {
            this.sittings.delete(engineer.id);
            throw error;
        }
    }

    private free(engineer: string, taken: Taken): Taken {
        this.sittings.delete(engineer);
        return taken;
    }

    private async ticketFor(order: StintOrder, ticket: TicketInHand): Promise<TicketRecord | string> {
        const { store, github } = this.house;
        const { tickets } = store.state;
        const known = store.ticket(order.world, ticket.number);
        const pr = known ? known.pr : ticket.pr;
        if (order.kind === 'review' && !pr) return `ticket ${ticket.number} has no open pull request to review`;
        if (known) return known;
        const taken = (name: string) => tickets.some((t) => t.branch === name);
        const fresh = `works/${ticket.number}-${slugOf(ticket.title)}`;
        const theirs = ticket.branch ?? (pr ? (await github.view(pr)).branch : null);
        if (theirs && !theirs.startsWith('works/')) return `${theirs} is not a branch of a ticket`;
        const branch = theirs ?? (taken(fresh) ? `${fresh}-${order.world.slice(0, 4)}` : fresh);
        const record: TicketRecord = { world: order.world, number: ticket.number, branch, pr, pushed: null, seen: null, heard: [], landed: [] };
        tickets.push(record);
        return record;
    }

    private begin(order: StintOrder, ticket: TicketRecord | null): Stint {
        const { store, news } = this.house;
        const stint: Stint = {
            id: order.id, world: order.world, kind: order.kind, engineer: order.engineer,
            ticket: ticket?.number ?? null, branch: ticket?.branch ?? null, pr: ticket?.pr ?? null,
            startedAt: Date.now(), endedAt: null, outcome: null, usd: 0, commits: [], stat: null, said: null, error: null,
        };
        const sitting = new Sitting(this.house, order, stint, ticket);
        this.sittings.set(order.engineer.id, sitting);
        store.state.engineers = [...store.state.engineers.filter((e) => e.id !== order.engineer.id), { ...order.engineer, world: order.world }];
        store.state.stints.push(stint);
        store.save();
        news.push('began', `${order.engineer.name} sat down to ${order.kind}${ticket ? ` ticket ${ticket.number}` : ''}`, { stint }, order.world);
        sitting.run().catch((error) => {
            stint.outcome = 'failed';
            stint.error = messageOf(error).slice(0, 600);
        }).finally(() => {
            this.sittings.delete(order.engineer.id);
            if (this.sittings.size === 0) clear(this.house.user);
            this.end(stint);
        });
        return stint;
    }

    private end(stint: Stint) {
        const { store, news } = this.house;
        stint.endedAt = Date.now();
        news.push('ended', `${stint.engineer.name} got up: ${stint.outcome}`, { stint }, stint.world);
        delete store.state.starts[stint.id];
        store.save();
    }

    private async recover() {
        const { store, news, pulse } = this.house;
        for (const stint of store.state.stints.filter((s) => s.endedAt === null)) {
            const told = news.find((e) => e.kind === 'ended' && (e.data?.stint as Stint).id === stint.id);
            if (told) {
                Object.assign(stint, told.data?.stint);
                continue;
            }
            stint.outcome = 'restarted';
            const from = store.state.starts[stint.id];
            const ticket = stint.ticket === null ? undefined : store.ticket(stint.world, stint.ticket);
            if (from && ticket) {
                try {
                    const { commits, stat } = await keepWork(this.house, cloneFor(this.house, stint.engineer), ticket, from);
                    Object.assign(stint, { commits, stat, pr: ticket.pr });
                } catch (error) {
                    stint.error = `What they had could not be put away: ${messageOf(error).slice(0, 300)}`;
                }
            }
            stint.usd = (await pulse.tab().catch(() => null))?.stints?.[stint.id] ?? stint.usd;
            this.end(stint);
        }
        store.save();
    }
}
