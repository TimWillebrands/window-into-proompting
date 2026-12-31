import { type ChildProcess, spawn } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { sweep, type User } from './exec.ts';
import type { Model } from './meter.ts';
import type { Kind } from './types.ts';

export interface ConfigOptions {
    system: string;
    kind: Kind;
    model: Model;
    meterUrl: string;
    stint: string;
    mcp: { url: string; token: string };
    repo: string;
}

const Provider = 'meter';
const Agent = 'works';
const Hands = ['read', 'glob', 'grep', 'shell', 'skill', 'external_directory', 'works_*'];

const rule = (effect: 'allow' | 'deny') => (action: string, resource = '*') => ({ action, resource, effect });
const allow = rule('allow');
const deny = rule('deny');

export function configOf(o: ConfigOptions) {
    const { id, label, context, output, cacheRead } = o.model;
    return {
        $schema: 'https://opencode.ai/config.json',
        share: 'disabled',
        update: 'disable',
        snapshots: false,
        websearch: false,
        automations: false,
        instructions: [`${o.repo}/CLAUDE.md`],
        skills: [`${o.repo}/.agents/skills`, `${o.repo}/.claude/skills`],
        providers: {
            [Provider]: {
                name: 'Meter',
                env: ['CDU_METER_TAB'],
                package: '@opencode/ai/providers/openai-compatible',
                settings: { baseURL: o.meterUrl },
                headers: { 'x-cdu-stint': o.stint },
                models: {
                    [id]: {
                        name: label,
                        limit: { context, output },
                        cost: { input: o.model.in, output: o.model.out, cache: { read: cacheRead ?? o.model.in, write: o.model.in } },
                        ...(id.startsWith('anthropic/') && { compatibility: { cacheFormat: 'anthropic' } }),
                    },
                },
            },
        },
        mcp: {
            timeout: { execution: 300_000 },
            servers: { works: { type: 'remote', url: o.mcp.url, oauth: false, codemode: false, headers: { authorization: `Bearer ${o.mcp.token}` } } },
        },
        permissions: [
            deny('*'),
            ...[...Hands, ...(o.kind === 'build' ? ['edit'] : [])].map((action) => allow(action)),
            deny('shell', 'git push*'),
            deny('skill', 'report'),
            deny('skill', 'opencode'),
        ],
        agents: { [Agent]: { mode: 'primary', description: 'At the bench', system: o.system } },
    };
}

export interface Fault {
    message?: string;
    status?: number;
}

export interface Part {
    type: string;
    text?: string;
    name?: string;
    state?: { status: string; input?: unknown; error?: Fault };
}

export interface Message {
    id: string;
    type: string;
    time: { created: number; completed?: number };
    text?: string;
    content?: Part[];
    outcome?: 'succeeded' | 'failed' | 'interrupted';
    error?: Fault;
    retry?: { attempt: number; error?: Fault };
}

export interface StartOptions {
    bin: string;
    cwd: string;
    env: NodeJS.ProcessEnv;
    mark: string;
    user: User | null;
}

const UpWithinMs = 60_000;
const DownWithinMs = 3000;
const CallWithinMs = 30_000;
const KeptOutput = 2000;
const PageSize = 20;

export class Opencode {
    private readonly child: ChildProcess;
    private readonly mark: string;
    private readonly password: string;
    private readonly user: User | null;
    private base = '';
    private output = '';
    private gone: Promise<void>;
    private over = false;

    private constructor(options: StartOptions) {
        this.mark = options.mark;
        this.password = randomUUID();
        this.user = options.user;
        this.child = spawn(options.bin, ['serve', '--hostname', '127.0.0.1', '--port', '0'], {
            cwd: options.cwd,
            env: { ...options.env, OPENCODE_SERVER_PASSWORD: this.password },
            stdio: ['ignore', 'pipe', 'pipe'],
            detached: true,
            ...options.user,
        });
        for (const stream of [this.child.stdout, this.child.stderr]) stream?.setEncoding('utf8').on('data', (d) => (this.output = (this.output + d).slice(-KeptOutput)));
        this.gone = new Promise((done) => {
            const end = (why: string) => {
                this.over = true;
                this.output += why;
                done();
            };
            this.child.on('error', (error) => end(error.message));
            this.child.on('exit', (code, signal) => end(`\nexited with ${code ?? signal}`));
        });
    }

    static async start(options: StartOptions): Promise<Opencode> {
        const opencode = new Opencode(options);
        const deadline = Date.now() + UpWithinMs;
        while (!opencode.base) {
            const url = opencode.output.match(/listening on (http:\/\/[^\s"]+)/)?.[1];
            if (url) opencode.base = url.replace(/\/$/, '');
            else if (opencode.over || Date.now() > deadline) {
                await opencode.stop();
                throw new Error(`opencode didn't start: ${opencode.tail}`);
            } else await new Promise((done) => setTimeout(done, 50));
        }
        return opencode;
    }

    get dead() {
        return this.over;
    }

    get tail() {
        return this.output.trim().slice(-400);
    }

    async open(id: string | undefined, directory: string, model: string, title: string): Promise<{ id: string; resumed: boolean }> {
        if (id && (await this.call('GET', `/api/session/${id}`).catch(() => null))) return { id, resumed: true };
        const { data } = (await this.call('POST', '/api/session', { agent: Agent, model: { providerID: Provider, id: model }, location: { directory }, title })) as { data: { id: string } };
        return { id: data.id, resumed: false };
    }

    async prompt(session: string, text: string): Promise<string> {
        const { data } = (await this.call('POST', `/api/session/${session}/prompt`, { text, delivery: 'steer' })) as { data: { id: string } };
        return data.id;
    }

    async interrupt(session: string) {
        await this.call('POST', `/api/session/${session}/interrupt`);
    }

    async since(session: string, known: (id: string) => boolean): Promise<Message[]> {
        const found: Message[] = [];
        let cursor: string | undefined;
        do {
            const page = (await this.call('GET', `/api/session/${session}/message?limit=${PageSize}&${cursor ? `cursor=${encodeURIComponent(cursor)}` : 'order=desc'}`)) as { data: Message[]; cursor?: { next?: string } };
            for (const message of page.data) {
                if (known(message.id)) return found.reverse();
                found.push(message);
            }
            cursor = page.data.length > 0 ? page.cursor?.next : undefined;
        } while (cursor);
        return found.reverse();
    }

    async stop() {
        this.signal('SIGTERM');
        await Promise.race([this.gone, new Promise((done) => setTimeout(done, DownWithinMs))]);
        this.signal('SIGKILL');
        await sweep(this.mark, this.user);
    }

    private signal(name: NodeJS.Signals) {
        if (!this.child.pid) return;
        try {
            process.kill(-this.child.pid, name);
        } catch {}
    }

    private async call(method: string, path: string, body?: unknown): Promise<unknown> {
        const answer = await fetch(this.base + path, {
            method,
            headers: { authorization: `Basic ${Buffer.from(`opencode:${this.password}`).toString('base64')}`, 'content-type': 'application/json' },
            body: body === undefined ? undefined : JSON.stringify(body),
            signal: AbortSignal.timeout(CallWithinMs),
        });
        const text = await answer.text();
        if (!answer.ok) throw new Error(`opencode ${method} ${path.split('?')[0]}: ${answer.status} ${text.slice(0, 300)}`);
        return text ? JSON.parse(text) : null;
    }
}
