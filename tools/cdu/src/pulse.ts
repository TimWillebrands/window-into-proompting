import { messageOf } from './exec.ts';
import type { Allowance, Trouble } from './types.ts';
import type { Model } from './meter.ts';

export interface TabReading extends Allowance {
    stints?: Record<string, number>;
    trouble: { status: number; text: string } | null;
}

export interface PulseOptions {
    meterUrl: string;
    tab: string;
    everyMs: number;
    trouble: Trouble | null;
    onChange: (trouble: Trouble | null) => void;
}

const Patience = 5000;
const ProbePatience = 60_000;
const FirstTries = 4;
const FirstPauseMs = 2000;
const UnreachableRetryMs = 30_000;

export class Pulse {
    readonly ready: Promise<void>;
    model: Model | null = null;
    private readonly options: PulseOptions;
    private now: Trouble | null;
    private checking: Promise<void> | null = null;
    private timer: NodeJS.Timeout | null = null;

    constructor(options: PulseOptions) {
        this.options = options;
        this.now = options.trouble;
        this.ready = this.first();
    }

    get trouble() {
        return this.now;
    }

    async learn() {
        this.model = ((await this.meter('models')) as { data: Model[] }).data[0] ?? null;
    }

    async tab(): Promise<TabReading> {
        return (await this.meter('tab')) as TabReading;
    }

    verify(): Promise<void> {
        this.checking ??= this.look().finally(() => {
            this.checking = null;
            this.plan();
        });
        return this.checking;
    }

    close() {
        if (this.timer) clearTimeout(this.timer);
    }

    private async meter(path: string, init: RequestInit = {}) {
        const answer = await fetch(`${this.options.meterUrl}/${path}`, {
            signal: AbortSignal.timeout(Patience),
            ...init,
            headers: { authorization: `Bearer ${this.options.tab}`, 'content-type': 'application/json' },
        });
        if (!answer.ok) throw new Error(`the Meter said ${answer.status}`);
        return answer.json();
    }

    private async first() {
        for (let tries = 1; tries < FirstTries && !(await this.meter('models').catch(() => null)); tries++) {
            await new Promise((done) => setTimeout(done, FirstPauseMs));
        }
        await this.verify();
    }

    private async look() {
        try {
            await this.learn();
            if (!this.model) return this.set({ status: null, text: 'the Meter allows no model' });
            const body = JSON.stringify({
                model: this.model.id,
                messages: [{ role: 'user', content: 'Reply with: ok' }],
                ...(this.now?.status !== 402 && { max_tokens: 1 }),
            });
            const well = await this.meter('chat/completions', { method: 'POST', body, signal: AbortSignal.timeout(ProbePatience) }).then(() => true, () => false);
            if (well) return this.set(null);
            const { trouble } = await this.tab();
            if (trouble) this.set({ status: trouble.status, text: trouble.text });
            else if (this.now?.status === null) this.set(null);
        } catch (error) {
            this.set({ status: null, text: `the Meter can't be reached: ${messageOf(error)}` });
        }
    }

    private set(next: Omit<Trouble, 'since'> | null) {
        const was = this.now;
        if (next && was && was.status === next.status && was.text === next.text) return;
        if (!next && !was) return;
        this.now = next && { ...next, since: was?.since ?? Date.now() };
        this.options.onChange(this.now);
    }

    private plan() {
        if (this.timer) clearTimeout(this.timer);
        if (!this.now) return;
        const wait = this.now.status === null ? Math.min(UnreachableRetryMs, this.options.everyMs) : this.options.everyMs;
        this.timer = setTimeout(() => void this.verify(), wait);
        this.timer.unref();
    }
}
