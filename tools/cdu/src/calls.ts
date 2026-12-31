import { randomUUID } from 'node:crypto';
import type { Feed } from './feed.ts';
import type { Said } from './mcp.ts';
import type { Args } from './tools.ts';
import type { Stint } from './types.ts';

export type Answer = Said & { came: boolean };

export const NoAnswer = 'No answer came. Whether it was recorded is unknown, so look before you do it again.';
const KeptOver = 1000;

export class Calls {
    private readonly waiting = new Map<string, { stint: string; settle: (answer: Answer) => void }>();
    private readonly over = new Set<string>();
    private readonly news: Feed;
    private readonly patience: number;

    constructor(news: Feed, patience: number) {
        this.news = news;
        this.patience = patience;
    }

    ask(stint: Stint, tool: string, args: Args): Promise<Answer> {
        const id = randomUUID();
        return new Promise((done) => {
            const settle = (answer: Answer) => {
                clearTimeout(timer);
                this.waiting.delete(id);
                this.over.add(id);
                if (this.over.size > KeptOver) this.over.delete(this.over.values().next().value as string);
                done(answer);
            };
            const timer = setTimeout(() => settle({ text: NoAnswer, refused: true, came: false }), this.patience);
            this.waiting.set(id, { stint: stint.id, settle });
            this.news.push('call', `${stint.engineer.name}: ${tool}`, {
                id, tool, engineer: stint.engineer, stint: stint.id, ticket: stint.ticket, args, expiresAt: Date.now() + this.patience,
            }, stint.world);
        });
    }

    answer(id: string, text: string, refused: boolean): 204 | 404 | 410 {
        const call = this.waiting.get(id);
        if (!call) return this.over.has(id) ? 410 : 404;
        call.settle({ text, refused, came: true });
        return 204;
    }

    drop(stint: string) {
        for (const call of [...this.waiting.values()]) if (call.stint === stint) call.settle({ text: NoAnswer, refused: true, came: false });
    }
}
