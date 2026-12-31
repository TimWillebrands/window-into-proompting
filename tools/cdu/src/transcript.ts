import type { Fault, Message, Part } from './opencode.ts';

export type LineKind = 'say' | 'thought' | 'tool' | 'failed' | 'status' | 'heard';

export interface Line {
    kind: LineKind;
    text: string;
}

const MaxLine = 400;
const MaxSaid = 2000;

export const clip = (text: string, max = MaxLine) => (text.length > max ? `${text.slice(0, max)}…` : text);

function describe(part: Part, root: string): string {
    const tool = (part.name ?? 'tool').replace(/^works_/, '');
    const args = (part.state?.input ?? {}) as Record<string, unknown>;
    const target = args.command ?? args.path ?? args.filePath ?? args.pattern;
    if (typeof target === 'string') return `${tool} ${target.replaceAll(`${root}/`, '').replaceAll(root, '.')}`;
    return Object.keys(args).length > 0 ? `${tool} ${JSON.stringify(args)}` : tool;
}

const faultText = (fault: Fault | undefined) => fault?.message ?? 'it failed';

export class Transcript {
    said: string | null = null;
    private readonly told = new Set<string>();
    private readonly closed = new Set<string>();
    private readonly root: string;

    constructor(root: string) {
        this.root = root;
    }

    skip(id: string) {
        this.closed.add(id);
    }

    knows(id: string) {
        return this.closed.has(id);
    }

    read(message: Message): Line[] {
        const done = message.type !== 'assistant' || message.time.completed !== undefined;
        const lines = message.type === 'assistant' ? this.assistant(message, done) : message.type === 'compaction' ? this.once(message.id, 'status', 'folding older memory away') : [];
        if (done) this.closed.add(message.id);
        return lines;
    }

    private assistant(message: Message, done: boolean): Line[] {
        const parts = message.content ?? [];
        const lines = parts.flatMap((part, at) => {
            const key = `${message.id}:${at}`;
            if (part.type === 'tool') return this.tool(key, part);
            if (!done && at === parts.length - 1) return [];
            const text = part.text?.trim();
            if (!text || (part.type !== 'text' && part.type !== 'reasoning')) return [];
            if (part.type === 'text') this.said = clip(text, MaxSaid);
            return this.once(key, part.type === 'text' ? 'say' : 'thought', text);
        });
        if (message.retry) lines.push(...this.once(`${message.id}:retry${message.retry.attempt}`, 'status', `trying again: ${faultText(message.retry.error)}`));
        if (message.error && done) lines.push(...this.once(`${message.id}:error`, 'failed', faultText(message.error)));
        return lines;
    }

    private tool(key: string, part: Part): Line[] {
        const status = part.state?.status;
        if (status !== 'running' && status !== 'completed' && status !== 'error') return [];
        const lines = this.once(key, 'tool', describe(part, this.root));
        if (status === 'error') lines.push(...this.once(`${key}:error`, 'failed', faultText(part.state?.error)));
        return lines;
    }

    private once(key: string, kind: LineKind, text: string): Line[] {
        if (this.told.has(key)) return [];
        this.told.add(key);
        if (kind === 'tool' || kind === 'failed') return [{ kind, text: clip(text.replace(/\s+/g, ' ')) }];
        return text.split('\n').filter((l) => l.trim()).map((l) => ({ kind, text: clip(l.trim()) }));
    }
}
