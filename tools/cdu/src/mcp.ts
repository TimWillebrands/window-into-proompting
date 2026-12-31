import { randomBytes } from 'node:crypto';
import http from 'node:http';
import type { AddressInfo } from 'node:net';
import { readJson, send } from './http.ts';
import { type Args, schemaOf, type Tool } from './tools.ts';

export interface Said {
    text: string;
    refused: boolean;
}

export interface Chair {
    tools: Tool[];
    use(name: string, args: Args): Promise<Said>;
}

export class Counter {
    private readonly chairs = new Map<string, Chair>();
    private readonly server = http.createServer((req, res) => {
        this.serve(req, res).catch((error) => {
            if (!res.headersSent) send(res, 500, { error: String(error) });
        });
    });

    listen(): Promise<void> {
        return new Promise((done) => this.server.listen(0, '127.0.0.1', done));
    }

    close() {
        this.server.close();
        this.server.closeAllConnections();
    }

    seat(chair: Chair): { url: string; token: string; leave: () => void } {
        const token = randomBytes(32).toString('hex');
        this.chairs.set(token, chair);
        return { url: `http://127.0.0.1:${(this.server.address() as AddressInfo).port}/mcp`, token, leave: () => this.chairs.delete(token) };
    }

    private async serve(req: http.IncomingMessage, res: http.ServerResponse) {
        const chair = this.chairs.get((req.headers.authorization ?? '').replace(/^Bearer /, ''));
        if (!chair) return send(res, 401, { error: 'whose bench is this' });
        if (req.method !== 'POST') return send(res, 405, { error: 'POST only' });
        const message = await readJson(req);
        if (!message || typeof message.method !== 'string') return send(res, 400, { error: 'not a message' });
        if (message.id === undefined) return void res.writeHead(202).end();
        const reply = (result: unknown) => send(res, 200, { jsonrpc: '2.0', id: message.id, result });
        const params = (message.params ?? {}) as { protocolVersion?: string; name?: string; arguments?: Args };
        switch (message.method) {
            case 'initialize':
                return reply({ protocolVersion: params.protocolVersion, capabilities: { tools: {} }, serverInfo: { name: 'works', version: '1' } });
            case 'ping':
                return reply({});
            case 'tools/list':
                return reply({ tools: chair.tools.map((t) => ({ name: t.name, description: t.description, inputSchema: schemaOf(t) })) });
            case 'tools/call': {
                const said = await chair.use(params.name ?? '', params.arguments ?? {});
                return reply({ content: [{ type: 'text', text: said.text }], isError: said.refused });
            }
            default:
                return send(res, 200, { jsonrpc: '2.0', id: message.id, error: { code: -32601, message: 'nothing here by that name' } });
        }
    }
}
