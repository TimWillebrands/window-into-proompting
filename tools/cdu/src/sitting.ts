import { chownSync, mkdirSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import type { Clone, Seated } from './clone.ts';
import { messageOf } from './exec.ts';
import { systemOf } from './frame.ts';
import { quiet } from './github.ts';
import { benchEnv, cleaner, cloneFor, type House, markOf } from './house.ts';
import type { Said } from './mcp.ts';
import { configOf, type Fault, Opencode } from './opencode.ts';
import type { TicketRecord } from './store.ts';
import { type Args, check, Tools } from './tools.ts';
import { clip, type LineKind, Transcript } from './transcript.ts';
import type { Outcome, Pr, Stint, StintOrder, Verdict } from './types.ts';

interface Ending {
    outcome: Outcome;
    error?: string;
}

const LastWordsMs = 45_000;
const InterruptMs = 10_000;
const Telling = new Set(['team_say', 'ticket_comment', 'ticket_file']);
const Unfinished = {
    build: "You got up without handing the ticket in or putting it down. If it's done, call works_hand_in. If it isn't, go on, or call works_put_down and say why.",
    review: "You got up without giving a verdict or putting it down. If it's done, call works_give_verdict. If it isn't, go on, or call works_put_down and say why.",
    look: 'You got up without telling anyone what you found. Nobody reads what you write here: say it with works_team_say, also when you could not find out.',
};
const LastWords = new Set(['team_say', 'team_read', 'ticket_comment', 'ticket_file', 'ticket_show', 'ticket_list']);
const WarnShare = 0.2;
const WarnAtMostMs = 5 * 60_000;
const NudgeShare = 0.1;
const MaxTitle = 200;

const no = (text: string): Said => ({ text, refused: true });
const yes = (text: string): Said => ({ text, refused: false });
const plural = (n: number, what: string) => `${n} ${what}${n === 1 ? '' : 's'}`;
const minutesOf = (ms: number) => plural(Math.max(1, Math.round(ms / 60_000)), 'minute');
const pause = (ms: number) => new Promise((done) => setTimeout(done, ms));

export class Sitting {
    readonly stint: Stint;
    private readonly house: House;
    private readonly order: StintOrder;
    private readonly ticket: TicketRecord | null;
    private readonly clone: Clone;
    private readonly clean: (text: string) => string;
    private readonly transcript: Transcript;
    private readonly deadline: number;
    private readonly sent = new Set<string>();
    private readonly unsaid: string[] = [];
    private opencode: Opencode | null = null;
    private session: string | null = null;
    private settled: { outcome: Outcome; at: number } | null = null;
    private resting: { fault: Fault | null } | null = null;
    private leaving = false;
    private closing = false;
    private stopping = false;
    private using: Promise<unknown> = Promise.resolve();
    private sorted = false;
    private told = false;
    private warned = false;
    private nudged = false;
    private overCap = false;
    private reading: string | null = null;

    constructor(house: House, order: StintOrder, stint: Stint, ticket: TicketRecord | null) {
        this.house = house;
        this.order = order;
        this.stint = stint;
        this.ticket = ticket;
        this.clone = cloneFor(house, order.engineer);
        this.clean = cleaner(house.config);
        this.transcript = new Transcript(this.clone.repo);
        this.deadline = stint.startedAt + order.minutes * 60_000;
    }

    get open() {
        return !this.settled && !this.stopping && this.stint.endedAt === null;
    }

    async say(from: string, text: string) {
        this.line('heard', `${from}: ${text}`);
        await this.tell(`${from} says to you: ${text}\n\n(If it wants an answer, give it in the team channel. Then go on with what you were doing.)`);
    }

    stop() {
        this.stopping = true;
        this.house.calls.drop(this.stint.id);
    }

    async run() {
        let ending: Ending;
        const chair = this.house.counter.seat({ tools: Tools.filter((t) => t.in.includes(this.order.kind)), use: (name, args) => this.use(name, args) });
        try {
            const facts = await this.sitDown();
            await this.wake(chair);
            ending = await this.work(facts);
        } catch (error) {
            ending = { outcome: 'failed', error: messageOf(error) };
        }
        chair.leave();
        this.house.calls.drop(this.stint.id);
        await this.using;
        await this.opencode?.stop();
        await this.spend();
        await this.putAway().catch((error) => {
            ending = { ...ending, error: [ending.error, `the bench could not be put away: ${messageOf(error)}`].filter(Boolean).join('; ') };
        });
        this.stint.said = this.transcript.said && this.clean(this.transcript.said);
        this.stint.outcome = this.settled?.outcome ?? ending.outcome;
        this.stint.error = ending.error ? clip(this.clean(ending.error), 600) : null;
        this.line(this.stint.error ? 'failed' : 'status', this.stint.error ?? `got up: ${this.stint.outcome}`);
    }

    private line(kind: LineKind, text: string) {
        this.house.lines.push(kind, clip(this.clean(text)), { stint: this.stint.id }, this.stint.world);
    }

    private async sitDown(): Promise<string> {
        const { hub, config, store } = this.house;
        const { kind } = this.order;
        await hub.refresh().catch((error) => this.line('status', `GitHub could not be reached, so this is how it was: ${messageOf(error)}`));
        await this.clone.ensure();
        const time = `You have about ${minutesOf(this.order.minutes * 60_000)}.`;
        if (kind === 'build' && this.ticket) {
            const seated = await this.clone.build(this.ticket.branch, this.ticket.pushed, wipOf(this.ticket));
            store.state.starts[this.stint.id] = seated.from;
            store.save();
            return `${await this.where(seated, this.ticket)} ${time}`;
        }
        if (this.ticket) {
            this.reading = await this.clone.detach(`refs/remotes/origin/${this.ticket.branch}`);
            return `The work on ${this.ticket.branch}${this.ticket.pr ? ` (pull request ${this.ticket.pr})` : ''} is checked out. ${time}`;
        }
        await this.clone.detach(this.clone.base);
        return `Your checkout is what is on ${config.base} now. ${time}`;
    }

    private async where(seated: Seated, ticket: TicketRecord): Promise<string> {
        const { base } = this.house.config;
        const { commits } = await this.clone.made([this.clone.base], 'HEAD');
        const so = seated.fresh || commits.length === 0 ? `a new branch from ${base}` : `${plural(commits.length, 'commit')} on it so far`;
        const pr = ticket.pr ? ` Pull request ${ticket.pr} is open for it.` : '';
        const behind = seated.behind.length > 0
            ? ` ${base} has moved on and doesn't merge cleanly into it: ${seated.behind.join(', ')}. Merge origin/${base} and settle that before you hand in.`
            : '';
        const left = seated.unfinished.length > 0 ? ` What was left unfinished last time is there, not committed: ${seated.unfinished.slice(0, 20).map((l) => l.slice(3)).join(', ')}.` : '';
        return `You're on ${ticket.branch}: ${so}.${left}${pr}${behind}`;
    }

    private async wake(mcp: { url: string; token: string }) {
        const { config, pulse, user, store } = this.house;
        const { engineer, kind, world } = this.order;
        if (!pulse.model) throw new Error('the Meter has no model');
        if (this.stopping) return;
        const conf = path.join(config.home, 'conf', engineer.id);
        const file = path.join(conf, 'opencode.json');
        mkdirSync(conf, { recursive: true, mode: 0o750 });
        const settings = configOf({ system: systemOf(this.order.identity, kind), kind, model: pulse.model, meterUrl: config.meterUrl, stint: this.stint.id, mcp, repo: this.clone.repo });
        writeFileSync(file, JSON.stringify(settings, null, 2), { mode: 0o640 });
        if (user) for (const readable of [conf, file]) chownSync(readable, 0, user.gid);
        this.opencode = await Opencode.start({
            bin: config.opencode,
            cwd: this.clone.repo,
            env: {
                ...benchEnv(config, engineer),
                OPENCODE_CONFIG_DIR: conf,
                OPENCODE_CONFIG_PROJECT_DISABLE: '1',
                OPENCODE_DISABLE_MODELS_FETCH: '1',
                OPENCODE_DISABLE_AUTOUPDATE: '1',
                OPENCODE_FILEWATCHER_DISABLE: '1',
            },
            mark: markOf(config, engineer.id),
            user,
        });
        const key = this.ticket && `${engineer.id}/${world}/${this.ticket.number}`;
        const title = this.ticket ? `Ticket ${this.ticket.number}` : 'Sorting';
        const { id } = await this.opencode.open(key ? store.state.sessions[key] : undefined, this.clone.repo, pulse.model.id, title);
        for (const message of await this.opencode.since(id, () => false)) this.transcript.skip(message.id);
        if (key) {
            store.state.sessions[key] = id;
            store.save();
        }
        this.session = id;
    }

    private async work(facts: string): Promise<Ending> {
        if (this.stopping) return { outcome: 'stopped' };
        this.line('heard', this.order.brief);
        await this.tell(`${this.order.brief}\n\n${facts}`);
        for (const text of this.unsaid.splice(0)) await this.tell(text);
        const warnAt = this.deadline - Math.min(WarnAtMostMs, this.order.minutes * 60_000 * WarnShare);
        for (;;) {
            await pause(this.house.config.tickMs);
            const { idle, fault } = await this.look();
            await this.spend();
            if (this.stopping) return this.cut('stopped');
            if (this.settled) {
                if (idle || Date.now() > this.settled.at + LastWordsMs) return this.cut(this.settled.outcome);
                continue;
            }
            if (this.stint.usd >= this.order.usd) return this.cut('out-of-money');
            if (Date.now() >= this.deadline) return this.cut('out-of-time');
            if (idle) {
                const ending = await this.gotUp(fault);
                if (ending) return ending;
            } else if (!this.warned && Date.now() >= warnAt) {
                this.warned = true;
                const what = this.order.kind === 'build' ? 'Commit what is good, then hand it in or put it down. What you leave stays on the branch.' : 'Finish what you are on and say what you found.';
                await this.tell(`You have ${minutesOf(this.deadline - Date.now())} left at your desk. ${what}`);
            }
        }
    }

    private async gotUp(fault: Fault | null): Promise<Ending | null> {
        if (fault) {
            await this.house.pulse.verify();
            await this.spend();
        }
        if (this.leaving) return { outcome: 'put-down' };
        if (this.overCap) return { outcome: 'out-of-money' };
        if (fault) {
            return { outcome: 'failed', error: `the model: ${fault.message ?? 'it failed'}${fault.status ? ` (${fault.status})` : ''}` };
        }
        if (this.order.kind === 'sort') return { outcome: this.sorted ? 'sorted' : 'left' };
        if (this.order.kind === 'look' && this.told) return { outcome: 'told' };
        const timeLeft = this.deadline - Date.now() > this.order.minutes * 60_000 * NudgeShare;
        const moneyLeft = this.order.usd - this.stint.usd > this.order.usd * NudgeShare;
        if (this.nudged || !timeLeft || !moneyLeft) return { outcome: 'left' };
        this.nudged = true;
        this.line('status', 'got up without finishing, and was asked about it');
        await this.tell(Unfinished[this.order.kind]);
        return null;
    }

    private async look(): Promise<{ idle: boolean; fault: Fault | null }> {
        if (!this.opencode || !this.session) return { idle: false, fault: null };
        if (this.opencode.dead) throw new Error(`opencode stopped: ${this.opencode.tail}`);
        const messages = await this.opencode.since(this.session, (id) => this.transcript.knows(id));
        for (const message of messages) {
            this.sent.delete(message.id);
            for (const { kind, text } of this.transcript.read(message)) this.line(kind, text);
        }
        const last = messages.at(-1);
        if (last) this.resting = last.type === 'idle' ? { fault: last.outcome === 'failed' ? (last.error ?? {}) : null } : null;
        return { idle: this.resting !== null && this.sent.size === 0, fault: this.resting?.fault ?? null };
    }

    private async tell(text: string) {
        if (!this.opencode || !this.session) {
            this.unsaid.push(text);
            return;
        }
        this.sent.add(await this.opencode.prompt(this.session, text));
    }

    private async cut(outcome: Outcome): Promise<Ending> {
        this.closing = true;
        await this.using;
        if (this.opencode && this.session && !this.resting) {
            await this.opencode.interrupt(this.session).catch(() => {});
            const until = Date.now() + InterruptMs;
            while (Date.now() < until && !this.resting) {
                await pause(Math.min(200, this.house.config.tickMs));
                await this.look();
            }
        }
        return { outcome };
    }

    private async spend() {
        const tab = await this.house.pulse.tab().catch(() => null);
        if (!tab) return;
        this.stint.usd = Math.max(this.stint.usd, tab.stints?.[this.stint.id] ?? 0);
        this.overCap = tab.usd >= tab.capUsd;
    }

    private async putAway() {
        if (!this.clone.exists) return;
        const from = this.house.store.state.starts[this.stint.id];
        if (this.ticket && this.order.kind === 'build' && from) {
            const work = await keepWork(this.house, this.clone, this.ticket, from);
            this.stint.commits = work.commits;
            this.stint.stat = work.stat;
            if (work.aside) this.line('status', `left in the middle of something git was doing; that is kept as ${work.aside}`);
            return;
        }
        if (!from) {
            await this.clone.unlock();
            await this.clone.tidy();
        }
    }

    private use(name: string, raw: Args): Promise<Said> {
        const used = this.using.then(() => this.answer(name, raw)).catch((error) => no(`That didn't work: ${this.clean(messageOf(error))}`));
        this.using = used;
        return used;
    }

    private async answer(name: string, raw: Args): Promise<Said> {
        const tool = Tools.find((t) => t.name === name && t.in.includes(this.order.kind));
        if (!tool) return no("You don't have that here.");
        if (this.settled && !LastWords.has(name)) return no("You're done here already. Get up.");
        if (this.stopping || this.closing) return no("Your time here is up. Get up.");
        const args = check(tool, raw);
        if (typeof args === 'string') return no(args);
        if (name === 'hand_in') return this.handIn(args as { title: string; body: string });
        if (name === 'give_verdict') return this.judge(args as { verdict: Verdict; body: string });
        if ((name === 'ticket_show' || name === 'ticket_comment') && args.number === undefined) {
            if (!this.ticket) return no('You have no ticket in hand, so say which one: number.');
            args.number = this.ticket.number;
        }
        const answer = await this.house.calls.ask(this.stint, name, args);
        if (name === 'put_down' && !answer.refused) this.settle('put-down');
        if (name === 'put_down' && !answer.came) this.leaving = true;
        if (name === 'ticket_sort' && !answer.refused) this.sorted = true;
        if (Telling.has(name) && !answer.refused) this.told = true;
        return answer;
    }

    private settle(outcome: Outcome) {
        this.settled = { outcome, at: Date.now() };
    }

    private async handIn(args: { title: string; body: string }): Promise<Said> {
        const { hub, github, store, news, config } = this.house;
        const ticket = this.ticket as TicketRecord;
        const { base } = config;
        const issue = this.order.ticket?.issue ?? null;
        const on = await this.clone.branch();
        if (on !== ticket.branch) return no(`Not handed in: you're on ${on ?? 'no branch'}, and this ticket's branch is ${ticket.branch}. Bring your work there first.`);
        const dirty = await this.clone.dirty();
        if (dirty.length > 0) return no(`Not handed in: there are uncommitted changes. Commit them or throw them away.\n${dirty.slice(0, 20).join('\n')}`);
        await hub.refresh();
        await this.clone.refresh();
        if (!(await this.clone.changes())) return no(`Not handed in: there are no commits on ${ticket.branch} that change anything against ${base}.`);
        const messages = await this.clone.messages();
        const loose = messages.find((m) => m.text === wipOf(ticket));
        if (loose) {
            return no(`Not handed in: ${loose.sha.slice(0, 8)} is unfinished work that was put away between two sittings, and every commit on the branch becomes public. Make clean commits of it first: git reset --soft $(git merge-base HEAD origin/${base}), look at git status, and commit what belongs there.`);
        }
        const closes = messages.flatMap((m) =>
            [...m.text.matchAll(/\b(?:close[sd]?|fix(?:e[sd])?|resolve[sd]?):?\s+#(\d+)/gi)].filter(([, n]) => Number(n) !== issue).map(([said]) => `${m.sha.slice(0, 8)} says "${said}"`));
        if (closes.length > 0) return no(`Not handed in: ${closes.join(', ')}, and GitHub would close that issue on merge. Ticket numbers aren't GitHub's. Reword the commit message.`);
        const conflicts = await this.clone.conflicts();
        if (conflicts.length > 0) return no(`Not handed in: it conflicts with ${base} in ${conflicts.join(', ')}. Merge origin/${base}, settle it, run the tests again and commit.`);
        const theirs = await hub.onGitHub(ticket.branch);
        const tip = await this.clone.head();
        if (theirs && theirs !== ticket.pushed && !(await this.clone.holds(theirs))) {
            return no(`Not handed in: someone else has put commits on ${ticket.branch}. Merge origin/${ticket.branch} first.`);
        }

        await hub.keep(ticket.branch, (file) => this.clone.bundle(ticket.branch, file));
        await hub.push(ticket.branch, theirs);
        ticket.pushed = tip;
        store.save();

        const title = quiet(this.clean(args.title), issue).replace(/\s+/g, ' ').slice(0, MaxTitle);
        const footer = [`Ticket ${ticket.number} at The Works, made by ${this.order.engineer.name}.`, ...(issue ? [`Closes #${issue}`] : [])].join('\n\n');
        const body = `${quiet(this.clean(args.body), issue).trim()}\n\n---\n${footer}`;
        const draft = this.order.colleagues.length > 0;
        const known = ticket.pr && (await github.view(ticket.pr)).pr.state === 'OPEN' ? ticket.pr : await github.openFor(ticket.branch);
        if (known) await github.edit(known, title, body);
        const number = known ?? (await github.create(ticket.branch, base, title, body, draft));
        ticket.pr = number;
        this.stint.pr = number;
        store.save();
        let { pr } = await github.view(number);
        if (pr.draft !== draft) {
            await github.ready(number, !draft);
            pr = { ...pr, draft };
        }
        ticket.seen = pr;
        store.save();
        this.settle('handed-in');
        news.push('handed-in', `${this.order.engineer.name} handed in ticket ${ticket.number}: ${title}`, { stint: this.stint.id, ticket: ticket.number, pr, title, body: this.clean(args.body) }, this.stint.world);
        return yes(`Handed in as pull request ${number}. ${draft ? `${this.order.colleagues.join(' or ')} can look at it now.` : 'It waits for the One now.'} You're done here: one line on how it went, and get up.`);
    }

    private async judge(args: { verdict: Verdict; body: string }): Promise<Said> {
        const { github, hub, news } = this.house;
        const ticket = this.ticket as TicketRecord;
        const number = (this.stint.pr ?? ticket.pr) as number;
        const { name } = this.order.engineer;
        const approve = args.verdict === 'approve';
        const { pr, tip } = await github.view(number);
        if (pr.state !== 'OPEN') return no(`Pull request ${number} is ${pr.state.toLowerCase()} already, so there is nothing to give a verdict on. Put it down.`);
        if (tip !== this.reading) {
            const read = this.reading;
            await hub.refresh();
            await this.clone.refresh();
            await this.clone.tidy();
            this.reading = await this.clone.detach(`refs/remotes/origin/${ticket.branch}`);
            return no(`Not given: there are commits on pull request ${number} you haven't seen. They're checked out now. Look at git diff ${read?.slice(0, 12)}..HEAD, run what it touches, and give your verdict on all of it.`);
        }
        if (pr.draft && approve) await github.ready(number, true);
        await github.comment(number, `**${name}** reviewed this: ${approve ? 'approved' : 'changes needed'}.\n\n${quiet(this.clean(args.body), this.order.ticket?.issue ?? null).trim()}`);
        this.settle('reviewed');
        news.push('reviewed', `${name} on ticket ${ticket.number}: ${args.verdict}`, { stint: this.stint.id, ticket: ticket.number, verdict: args.verdict, body: this.clean(args.body) }, this.stint.world);
        return yes(`Your verdict is on pull request ${number}. You're done here: one line on how it went, and get up.`);
    }
}

const wipOf = (ticket: TicketRecord) => `wip: ticket ${ticket.number}, unfinished at the end of a stint`;

export async function keepWork(house: Pick<House, 'hub'>, clone: Clone, ticket: TicketRecord, from: string[]) {
    await clone.unlock();
    const aside = await clone.wip(ticket.branch, wipOf(ticket), from[1]);
    if (await clone.ahead(ticket.branch)) await house.hub.keep(ticket.branch, (file) => clone.bundle(ticket.branch, file));
    return { ...(await clone.made(from, `refs/heads/${ticket.branch}`)), aside };
}
