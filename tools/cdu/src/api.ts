import { timingSafeEqual } from 'node:crypto';
import http from 'node:http';
import { readJson, send } from './http.ts';
import { parseOrder } from './order.ts';
import type { Works } from './works.ts';

const MostWaitSeconds = 25;

function same(a: string, b: string): boolean {
    const [left, right] = [Buffer.from(a), Buffer.from(b)];
    return left.length === right.length && timingSafeEqual(left, right);
}

export function createApi(works: Works, token: string) {
    const route = async (req: http.IncomingMessage, res: http.ServerResponse) => {
        if (!same(req.headers.authorization ?? '', `Bearer ${token}`)) return send(res, 401, { error: 'who are you' });
        const url = new URL(req.url ?? '/', 'http://cdu');
        const number = (name: string, fallback: number) => {
            const value = Number(url.searchParams.get(name) ?? fallback);
            return Number.isFinite(value) ? value : fallback;
        };
        const [what, id, action, ...rest] = url.pathname.slice(1).split('/');
        const at = `${req.method} ${what}${id ? '/:id' : ''}${action ? `/${action}` : ''}${rest.length > 0 ? '/…' : ''}`;
        switch (at) {
            case 'GET status':
                return send(res, 200, await works.status());
            case 'GET feed': {
                const world = url.searchParams.get('world');
                if (!world) return send(res, 400, { error: 'which world' });
                const gone = new AbortController();
                res.on('close', () => gone.abort());
                const waitMs = Math.min(MostWaitSeconds, Math.max(0, number('wait', 0))) * 1000;
                return send(res, 200, await works.feed({ world, news: number('news', 0), lines: number('lines', -1), waitMs, running: url.searchParams.get('running') }, gone.signal));
            }
            case 'POST stints': {
                const order = parseOrder(await readJson(req));
                if (typeof order === 'string') return send(res, 400, { error: order });
                const { status, ...taken } = await works.take(order);
                return send(res, status, 'stint' in taken ? taken.stint : taken);
            }
            case 'POST stints/:id/say': {
                const body = await readJson(req);
                if (typeof body?.from !== 'string' || typeof body.text !== 'string' || !body.from.trim() || !body.text.trim()) return send(res, 400, { error: 'from and text' });
                const status = await works.say(id, body.from.trim(), body.text.trim());
                return send(res, status, status === 202 ? {} : { error: status === 404 ? 'no such stint' : 'they are not at the bench' });
            }
            case 'POST stints/:id/stop': {
                const status = works.stop(id);
                return send(res, status, status === 202 ? {} : { error: 'no such stint' });
            }
            case 'GET stints/:id/lines':
                return send(res, 200, works.linesOf(id, number('after', 0)));
            case 'POST calls/:id': {
                const body = await readJson(req);
                if (typeof body?.text !== 'string') return send(res, 400, { error: 'text' });
                const status = works.answer(id, body.text, body.refused === true);
                if (status === 204) return void res.writeHead(204).end();
                return send(res, status, { error: status === 410 ? 'its time ran out' : 'no such call' });
            }
            default:
                return send(res, 404, { error: 'nothing here' });
        }
    };
    return http.createServer((req, res) => {
        route(req, res).catch((error) => {
            console.error(`${req.method} ${req.url}:`, error);
            if (!res.headersSent) send(res, 500, { error: 'it broke; see the log' });
        });
    });
}
