import { existsSync, readFileSync, renameSync, writeFileSync } from 'node:fs';
import type { Engineer, Pr, Stint, Trouble } from './types.ts';

export interface TicketRecord {
    world: string;
    number: number;
    branch: string;
    pr: number | null;
    pushed: string | null;
    seen: Pr | null;
    heard: string[];
    landed: { pr: number; sha: string }[];
}

export interface State {
    stints: Stint[];
    starts: Record<string, string[]>;
    engineers: (Engineer & { world: string })[];
    tickets: TicketRecord[];
    sessions: Record<string, string>;
    issues: Record<string, { title: string; body: string }>;
    trouble: Trouble | null;
}

const KeptStints = 2000;

export class Store {
    readonly state: State;
    private readonly path: string;

    constructor(path: string) {
        this.path = path;
        const empty: State = { stints: [], starts: {}, engineers: [], tickets: [], sessions: {}, issues: {}, trouble: null };
        this.state = existsSync(path) ? { ...empty, ...JSON.parse(readFileSync(path, 'utf8')) } : empty;
    }

    save() {
        this.state.stints.splice(0, Math.max(0, this.state.stints.length - KeptStints));
        writeFileSync(`${this.path}.tmp`, JSON.stringify(this.state));
        renameSync(`${this.path}.tmp`, this.path);
    }

    stint(id: string) {
        return this.state.stints.find((s) => s.id === id);
    }

    ticket(world: string, number: number) {
        return this.state.tickets.find((t) => t.world === world && t.number === number);
    }
}
