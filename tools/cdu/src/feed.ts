import { appendFileSync, existsSync, readFileSync, renameSync, writeFileSync } from 'node:fs';

export interface Entry {
    n: number;
    at: number;
    kind: string;
    text: string;
    world?: string;
    data?: Record<string, unknown>;
}

export interface Page {
    entries: Entry[];
    last: number;
}

const PageSize = 500;

export class Feed {
    private entries: Entry[] = [];
    private written = 0;
    private n = 0;
    private readonly path: string;
    private readonly keep: number;
    private readonly listeners = new Set<() => void>();

    constructor(path: string, keep: number) {
        this.path = path;
        this.keep = keep;
        if (!existsSync(path)) return;
        this.entries = readFileSync(path, 'utf8').split('\n').filter(Boolean).slice(-keep).flatMap((l) => {
            try {
                return [JSON.parse(l) as Entry];
            } catch {
                return [];
            }
        });
        this.n = this.entries.at(-1)?.n ?? 0;
        this.compact();
    }

    get last() {
        return this.n;
    }

    push(kind: string, text: string, data: Record<string, unknown>, world?: string): Entry {
        const entry: Entry = { n: ++this.n, at: Date.now(), kind, text, ...(world && { world }), data: structuredClone(data) };
        this.entries.push(entry);
        if (this.entries.length > this.keep) this.entries.splice(0, this.entries.length - this.keep);
        if (this.written >= this.keep * 2) this.compact();
        else {
            appendFileSync(this.path, `${JSON.stringify(entry)}\n`);
            this.written++;
        }
        for (const tell of this.listeners) tell();
        return entry;
    }

    after(n: number, wanted: (entry: Entry) => boolean): Page {
        const found = this.entries.filter((e) => e.n > n && wanted(e));
        const entries = found.slice(0, PageSize);
        return { entries, last: found.length > entries.length ? entries[entries.length - 1].n : this.n };
    }

    find(wanted: (entry: Entry) => boolean): Entry | undefined {
        return this.entries.findLast(wanted);
    }

    listen(tell: () => void): () => void {
        this.listeners.add(tell);
        return () => this.listeners.delete(tell);
    }

    private compact() {
        writeFileSync(`${this.path}.tmp`, this.entries.map((e) => `${JSON.stringify(e)}\n`).join(''));
        renameSync(`${this.path}.tmp`, this.path);
        this.written = this.entries.length;
    }
}
