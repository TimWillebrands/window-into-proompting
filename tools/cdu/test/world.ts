import { type ChildProcess, spawn } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import http from 'node:http';
import type { AddressInfo } from 'node:net';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { must } from '../src/exec.ts';
import type { Entry } from '../src/feed.ts';
import { createMeter, type Model } from '../src/meter.ts';
import type { Kind, Pr, Stint } from '../src/types.ts';

export type Call = [tool: string, args: Record<string, unknown>];
export interface Step {
    text?: string;
    calls?: Call[];
    status?: number;
    error?: string;
    waitMs?: number;
    tokens?: number;
}
export interface Ask {
    system: string;
    messages: { role: string; content: string | null }[];
    tools: string[];
    results: string[];
}

const Token = 'token-of-the-service';
const Tab = 'tab-of-the-service';
const GitHubToken = 'github-token-of-the-owner';
const Fake: Model = { id: 'fake/model', label: 'fake', in: 1, out: 1, context: 200_000, output: 8000 };

const listen = (server: http.Server) => new Promise<number>((done) => server.listen(0, '127.0.0.1', () => done((server.address() as AddressInfo).port)));
const pause = (ms: number) => new Promise((done) => setTimeout(done, ms));

export const shell = (command: string): Call => ['shell', { command }];
export const commit = (file: string, text: string, message: string) => shell(`printf '%s\\n' '${text}' > ${file} && git add -A && git commit -qm '${message}'`);

export class World {
    readonly id: string = randomUUID();
    readonly root = mkdtempSync(path.join(tmpdir(), 'cdu-test-'));
    readonly origin = path.join(this.root, 'origin.git');
    readonly desk = path.join(this.root, 'desk');
    readonly home = path.join(this.root, 'home');
    readonly asks: Ask[] = [];
    readonly answers: Record<string, (args: Record<string, unknown>) => { text: string; refused?: boolean } | null> = {};
    readonly github = path.join(this.root, 'github.json');
    readonly meter: ReturnType<typeof createMeter>;
    probe: Step = { text: 'ok' };
    probes = 0;
    news: Entry[] = [];
    lines: Entry[] = [];
    running = '';
    output = '';
    private readonly scripts = new Map<string, Step[]>();
    private readonly model: http.Server;
    private readonly env: Record<string, string>;
    private service: ChildProcess | null = null;
    private base = '';
    private following = false;

    private constructor(env: Record<string, string>, upstream: number, model: http.Server, capUsd: number) {
        this.env = env;
        this.model = model;
        this.meter = createMeter({
            upstream: `http://127.0.0.1:${upstream}/v1`, key: 'real-key', secret: 's', models: [Fake],
            tabs: [{ token: Tab, run: 'cdu', capUsd, capTokens: 1e12, usd: 0, tokens: 0, calls: 0, daily: true }],
        });
    }

    static async make(env: Record<string, string> = {}, capUsd = 100): Promise<World> {
        let world: World | null = null;
        const model = http.createServer((req, res) => void world?.think(req, res));
        world = new World(env, await listen(model), model, capUsd);
        await listen(world.meter.proxy);
        await must('git', ['init', '-q', '--bare', '-b', 'master', world.origin]);
        await must('git', ['clone', '-q', world.origin, world.desk]);
        mkdirSync(path.join(world.desk, '.agents/skills/forms'), { recursive: true });
        writeFileSync(path.join(world.desk, '.agents/skills/forms/SKILL.md'), '---\nname: forms\ndescription: How the forms go\n---\nbody\n');
        writeFileSync(path.join(world.desk, 'CLAUDE.md'), 'The rules of the house.\n');
        await world.land('world.txt', 'line one', 'the world begins');
        writeFileSync(world.github, JSON.stringify({ prs: {}, issues: [] }));
        return world;
    }

    async start() {
        const service = spawn(process.execPath, [path.join(import.meta.dirname, '..', 'src', 'main.ts')], {
            env: {
                PATH: `${path.join(import.meta.dirname, 'fake')}:${process.env.PATH}`, HOME: this.root, FAKE_GITHUB: this.github,
                CDU_HOME: this.home, CDU_TOKEN: Token, CDU_METER_TAB: Tab, GH_TOKEN: GitHubToken, CDU_PORT: '0', CDU_BIND: '127.0.0.1',
                CDU_ORIGIN: this.origin, CDU_GITHUB_REPO: 'the/world', CDU_METER_URL: `http://127.0.0.1:${(this.meter.proxy.address() as AddressInfo).port}/v1`,
                CDU_TICK_MS: '100', CDU_WATCH_SECONDS: '0.3', CDU_PROBE_SECONDS: '0.3', CDU_CALL_SECONDS: '10', CDU_COMMAND_SECONDS: '5', ...this.env,
            },
            stdio: ['ignore', 'pipe', 'pipe'],
        });
        this.service = service;
        let output = '';
        for (const stream of [service.stdout, service.stderr]) stream.setEncoding('utf8').on('data', (d) => {
            output += d;
            this.output += d;
        });
        await this.until(() => /CDU up on \S+:\d+/.test(output), 'the service is up');
        this.base = `http://127.0.0.1:${output.match(/CDU up on \S+:(\d+)/)?.[1]}`;
        if (!this.following) void this.follow();
    }

    async kill(signal: NodeJS.Signals = 'SIGKILL') {
        const service = this.service;
        this.service = null;
        if (!service || service.exitCode !== null) return;
        const gone = new Promise((done) => service.on('exit', done));
        service.kill(signal);
        await gone;
    }

    async end() {
        this.following = false;
        await this.kill('SIGTERM');
        for (const server of [this.model, this.meter.proxy]) {
            server.close();
            server.closeAllConnections();
        }
        rmSync(this.root, { recursive: true, force: true, maxRetries: 5, retryDelay: 100 });
    }

    script(name: string, ...steps: Step[]) {
        this.scripts.set(name, steps);
    }

    async api(route: string, body?: unknown, token = Token) {
        const [method, at] = route.split(' ');
        const answer = await fetch(this.base + at, { method, headers: { authorization: `Bearer ${token}`, 'content-type': 'application/json' }, body: body === undefined ? undefined : JSON.stringify(body) });
        const text = await answer.text();
        return { status: answer.status, body: text ? JSON.parse(text) : null };
    }

    order(kind: Kind, name: string, over: Record<string, unknown> = {}) {
        return {
            id: randomUUID(), world: this.id, kind, engineer: { id: `p-${name.toLowerCase()}`, name }, identity: `You are ${name}. You fix things.`,
            ticket: kind === 'sort' || kind === 'look' ? null : { number: 1, title: 'Saturdays last all week', issue: null, branch: null, pr: null },
            brief: 'You sit down at your desk.', colleagues: ['Justin'], minutes: 5, usd: 50, ...over,
        };
    }

    async sit(kind: Kind, name: string, over: Record<string, unknown> = {}): Promise<Stint> {
        const { status, body } = await this.api('POST /stints', this.order(kind, name, over));
        if (status !== 202) throw new Error(`${status} ${JSON.stringify(body)}`);
        return body;
    }

    async ended(id: string): Promise<Stint> {
        const entry = await this.told('ended', (d) => (d.stint as Stint).id === id);
        return entry.data?.stint as Stint;
    }

    async told(kind: string, about: (data: Record<string, unknown>) => boolean = () => true): Promise<Entry> {
        const find = () => this.news.find((e) => e.kind === kind && about(e.data ?? {}));
        await this.until(() => Boolean(find()), `news of ${kind}`);
        return find() as Entry;
    }

    count(kind: string) {
        return this.news.filter((e) => e.kind === kind).length;
    }

    async until(so: () => boolean, what: string, ms = 30_000) {
        const deadline = Date.now() + ms;
        while (!so()) {
            if (Date.now() > deadline) throw new Error(`waited too long for: ${what}\nnews: ${this.news.map((e) => `${e.kind} ${e.text}`).join('\n')}\nlines: ${this.lines.map((e) => `${e.kind} ${e.text}`).join('\n')}\n${this.output}`);
            await pause(30);
        }
    }

    git(...args: string[]) {
        return must('git', ['-C', this.desk, '-c', 'user.name=Tim', '-c', 'user.email=tim@example.com', ...args]);
    }

    async land(file: string, text: string, message = `change ${file}`): Promise<string> {
        writeFileSync(path.join(this.desk, file), `${text}\n`);
        await this.git('add', '-A');
        await this.git('commit', '-q', '-m', message);
        await this.git('push', '-q', 'origin', 'HEAD:master');
        return this.git('rev-parse', 'HEAD');
    }

    pushed(what: string, ...flags: string[]) {
        return must('git', ['-C', this.origin, 'log', ...flags, what]);
    }

    onGitHub() {
        return JSON.parse(readFileSync(this.github, 'utf8')) as { down?: boolean; hangs?: string; prs: Record<string, Record<string, unknown> & { body: string; comments: { body: string }[]; isDraft: boolean }>; issues: unknown[] };
    }

    change(edit: (hub: ReturnType<World['onGitHub']>) => void) {
        const hub = this.onGitHub();
        edit(hub);
        writeFileSync(this.github, JSON.stringify(hub));
    }

    ghLog() {
        return existsSync(`${this.github}.log`) ? readFileSync(`${this.github}.log`, 'utf8') : '';
    }

    pr(entry: Entry): Pr {
        return entry.data?.pr as Pr;
    }

    private async follow() {
        this.following = true;
        const last = { news: 0, lines: 0 };
        while (this.following) {
            try {
                const { body } = await this.api(`GET /feed?world=${this.id}&news=${last.news}&lines=${last.lines}&wait=2&running=${this.running}`);
                Object.assign(last, body.last);
                this.lines.push(...body.lines);
                for (const entry of body.news as Entry[]) {
                    this.news.push(entry);
                    if (entry.kind === 'call') void this.reply(entry);
                }
            } catch {
                await pause(50);
            }
        }
    }

    private async reply(entry: Entry) {
        const { id, tool, args } = entry.data as { id: string; tool: string; args: Record<string, unknown> };
        const answer = (this.answers[tool] ?? (() => ({ text: 'Done.' })))(args);
        if (answer) await this.api(`POST /calls/${id}`, answer);
    }

    private async think(req: http.IncomingMessage, res: http.ServerResponse) {
        let raw = '';
        for await (const chunk of req) raw += chunk;
        const body = JSON.parse(raw);
        const system = String(body.messages[0]?.role === 'system' ? body.messages[0].content : '');
        const name = system.match(/You are (\p{L}+)\./u)?.[1];
        if (!name) this.probes++;
        else {
            const messages = body.messages.slice(1).map((m: { role: string; content: unknown }) => ({ role: m.role, content: typeof m.content === 'string' ? m.content : JSON.stringify(m.content) }));
            this.asks.push({
                system, messages, tools: (body.tools ?? []).map((t: { function: { name: string } }) => t.function.name),
                results: messages.slice(messages.findLastIndex((m: { role: string }) => m.role === 'assistant') + 1).filter((m: { role: string }) => m.role === 'tool').map((m: { content: string }) => m.content),
            });
        }
        const step = name ? (this.scripts.get(name)?.shift() ?? { text: 'Nothing more to say.' }) : this.probe;
        if (step.waitMs) await pause(step.waitMs);
        if (step.status) {
            res.writeHead(step.status, { 'content-type': 'application/json' });
            res.end(JSON.stringify({ error: { message: step.error ?? 'no' } }));
            return;
        }
        const usage = { prompt_tokens: step.tokens ?? 1000, completion_tokens: 0, total_tokens: step.tokens ?? 1000 };
        if (!body.stream) {
            res.writeHead(200, { 'content-type': 'application/json' });
            res.end(JSON.stringify({ choices: [{ index: 0, message: { role: 'assistant', content: step.text }, finish_reason: 'stop' }], usage }));
            return;
        }
        res.writeHead(200, { 'content-type': 'text/event-stream' });
        const write = (delta: unknown, finish: string | null = null) => res.write(`data: ${JSON.stringify({ id: 'x', object: 'chat.completion.chunk', created: 1, model: 'fake', choices: [{ index: 0, delta, finish_reason: finish }] })}\n\n`);
        if (step.text) write({ role: 'assistant', content: step.text });
        if (step.calls) write({ role: 'assistant', tool_calls: step.calls.map(([tool, args], index) => ({ index, id: randomUUID(), type: 'function', function: { name: tool, arguments: JSON.stringify(args) } })) });
        write({}, step.calls ? 'tool_calls' : 'stop');
        res.end(`data: ${JSON.stringify({ choices: [], usage })}\n\ndata: [DONE]\n\n`);
    }
}
