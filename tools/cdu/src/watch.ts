import { messageOf } from './exec.ts';
import type { House } from './house.ts';
import type { TicketRecord } from './store.ts';

const Label = 'ready-for-agent';
const KeptHeard = 500;

export class Watch {
    private readonly house: House;
    private readonly running = new Map<string, string>();
    private timer: NodeJS.Timeout | null = null;
    private stopped = false;
    private going: Promise<void> | null = null;
    private readonly complained = new Map<string, string>();

    constructor(house: House) {
        this.house = house;
    }

    start() {
        const again = async () => {
            await this.round();
            if (this.stopped) return;
            this.timer = setTimeout(again, this.house.config.watchMs);
        };
        void again();
    }

    stop() {
        this.stopped = true;
        if (this.timer) clearTimeout(this.timer);
    }

    runs(world: string, version: string) {
        const sha = version.match(/^[0-9a-f]{7,40}(?![0-9a-f])/i)?.[0];
        if (!sha || this.running.get(world) === sha) return;
        this.running.set(world, sha);
        void this.try('live', () => this.live(false));
    }

    private async round() {
        const { store } = this.house;
        await this.try('issues', () => this.issues());
        for (const ticket of store.state.tickets.filter((t) => t.pr !== null)) await this.try(`ticket ${ticket.world}/${ticket.number}`, () => this.pr(ticket, ticket.pr as number));
        if (store.state.tickets.some((t) => t.landed.length > 0)) await this.try('live', () => this.live(true));
    }

    private async try(what: string, job: () => Promise<void>) {
        try {
            await job();
            this.complained.delete(what);
        } catch (error) {
            const why = messageOf(error);
            if (this.complained.get(what) !== why) console.error(`watching ${what}: ${why}`);
            this.complained.set(what, why);
        }
    }

    private async pr(ticket: TicketRecord, number: number) {
        const { github, news, store } = this.house;
        const { pr, known, merge } = await github.view(number);
        const words = await github.words(number);
        if (ticket.pr !== number) return;
        const about = { ticket: ticket.number };
        const push = (kind: string, text: string, data: Record<string, unknown>) => news.push(kind, text, { ...about, ...data }, ticket.world);
        for (const { id, at: _, ...word } of words) {
            if (ticket.heard.includes(id)) continue;
            ticket.heard = [...ticket.heard, id].slice(-KeptHeard);
            push('word', `${word.author} on ticket ${ticket.number}: ${word.body || word.verdict}`.slice(0, 400), { pr: number, ...word });
        }
        const was = ticket.seen;
        const now = known || !was ? pr : { ...pr, conflicts: was.conflicts };
        ticket.seen = now;
        if (now.state === 'OPEN') {
            if (was && (was.checks !== now.checks || was.conflicts !== now.conflicts)) {
                push('pr', `pull request ${number}: checks ${now.checks}${now.conflicts ? ', conflicts' : ''}`, { pr: now });
            }
        } else {
            ticket.pr = null;
            ticket.seen = null;
            if (now.state === 'MERGED' && merge) {
                ticket.landed.push({ pr: number, sha: merge });
                push('merged', `ticket ${ticket.number} is merged`, { pr: number, sha: merge });
            } else push('closed', `pull request ${number} was closed`, { pr: number });
        }
        store.save();
    }

    private live(fresh: boolean): Promise<void> {
        this.going = (this.going ?? Promise.resolve()).catch(() => {}).then(() => this.lookLive(fresh));
        return this.going;
    }

    private async lookLive(fresh: boolean) {
        const { hub, news, store } = this.house;
        const waiting = store.state.tickets.filter((t) => t.landed.length > 0 && this.running.has(t.world));
        if (waiting.length === 0) return;
        const missing = await Promise.all([...new Set(waiting.map((t) => this.running.get(t.world) as string))].map((sha) => hub.sha(sha)));
        if (fresh || missing.includes(null)) await hub.refresh();
        for (const ticket of waiting) {
            for (const landed of [...ticket.landed]) {
                if (!(await hub.contains(landed.sha, this.running.get(ticket.world) as string))) continue;
                ticket.landed = ticket.landed.filter((l) => l !== landed);
                news.push('live', `ticket ${ticket.number} is live`, { ticket: ticket.number, ...landed }, ticket.world);
                store.save();
            }
        }
    }

    private async issues() {
        const { github, news, store } = this.house;
        const open = await github.issues(Label);
        const { issues } = store.state;
        for (const { number, title, body, url } of open) {
            const was = issues[number];
            if (was && was.title === title && was.body === body) continue;
            issues[number] = { title, body };
            news.push('issue', `issue ${number}: ${title}`, { number, title, body, url });
            store.save();
        }
        for (const number of Object.keys(issues).map(Number).filter((n) => !open.some((i) => i.number === n))) {
            delete issues[number];
            news.push('issue-closed', `issue ${number} is off the list`, { number });
            store.save();
        }
    }
}
