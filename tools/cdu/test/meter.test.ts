import assert from 'node:assert/strict';
import http from 'node:http';
import type { AddressInfo } from 'node:net';
import { after, before, test } from 'node:test';
import { mkdtempSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { costOf, createMeter, dayOf, type Model, outputCap, restore, roll, type Tab, usageIn } from '../src/meter.ts';

const model: Model = { id: 'cheap', label: 'cheap', in: 1, out: 2, context: 1000, output: 100 };
const port = (server: http.Server) => (server.address() as AddressInfo).port;
const seen: { auth?: string; session?: string; body?: Record<string, unknown> } = {};

let refusing: { status: number; message: string } | null = null;
let gate: Promise<void> | null = null;
let breaking = false;

const upstream = http.createServer(async (req, res) => {
    let raw = '';
    for await (const chunk of req) raw += chunk;
    seen.auth = req.headers.authorization;
    seen.session = req.headers['x-session-id'] as string | undefined;
    seen.body = JSON.parse(raw);
    if (refusing) {
        res.writeHead(refusing.status, { 'content-type': 'application/json' });
        res.end(JSON.stringify({ error: { message: refusing.message } }));
        return;
    }
    if (gate) await gate;
    if (breaking) {
        res.writeHead(200, { 'content-type': 'text/event-stream' });
        res.write(`data: {"choices":[{"delta":{"content":"${'x'.repeat(3000)}"}}]}\n\n`, () => res.destroy());
        return;
    }
    if (seen.body?.stream) {
        res.writeHead(200, { 'content-type': 'text/event-stream' });
        res.write('data: {"choices":[{"delta":{"content":"hi"}}]}\n\n');
        res.end('data: {"choices":[],"usage":{"prompt_tokens":1000000,"completion_tokens":0,"total_tokens":1000000}}\n\ndata: [DONE]\n\n');
        return;
    }
    res.writeHead(200, { 'content-type': 'application/json' });
    res.end(JSON.stringify({ usage: { prompt_tokens: 10, completion_tokens: 5, total_tokens: 15, cost: 0.5 } }));
});

let meter: ReturnType<typeof createMeter>;

before(async () => {
    await new Promise<void>((done) => upstream.listen(0, '127.0.0.1', done));
    meter = createMeter({ upstream: `http://127.0.0.1:${port(upstream)}/v1`, key: 'real-key', secret: 's3', models: [model] });
    await new Promise<void>((done) => meter.proxy.listen(0, '127.0.0.1', done));
    await new Promise<void>((done) => meter.admin.listen(0, '127.0.0.1', done));
});

after(() => {
    upstream.close();
    meter.proxy.close();
    meter.admin.close();
});

const call = (token: string, body: unknown) =>
    fetch(`http://127.0.0.1:${port(meter.proxy)}/v1/chat/completions`, {
        method: 'POST',
        headers: { authorization: `Bearer ${token}`, 'content-type': 'application/json' },
        body: JSON.stringify(body),
    });

const open = (token: string, capUsd: number) =>
    fetch(`http://127.0.0.1:${port(meter.admin)}/tabs`, {
        method: 'POST',
        headers: { 'x-meter-secret': 's3' },
        body: JSON.stringify({ token, run: 'r', capUsd, capTokens: 1e9 }),
    });

test('prefers the upstream cost, falls back to list price', () => {
    assert.equal(costOf({ cost: 0.25, prompt_tokens: 1e6 }, model), 0.25);
    assert.equal(costOf({ prompt_tokens: 1e6, completion_tokens: 1e6 }, model), 3);
    assert.equal(costOf({ prompt_tokens: 1e6, prompt_tokens_details: { cached_tokens: 5e5 } }, { ...model, cacheRead: 0.1 }), 0.55);
});

test('finds usage in an SSE line and ignores the rest', () => {
    assert.deepEqual(usageIn('data: {"usage":{"total_tokens":3}}'), { total_tokens: 3 });
    assert.equal(usageIn('data: {"choices":[]}'), null);
    assert.equal(usageIn('data: [DONE]'), null);
});

test('refuses unknown runs and unknown models', async () => {
    assert.equal((await call('nobody', { model: 'cheap' })).status, 401);
    await open('t-model', 1);
    assert.equal((await call('t-model', { model: 'costly' })).status, 403);
});

test('swaps in the real key and tallies a plain response', async () => {
    await open('t-plain', 1);
    assert.equal((await call('t-plain', { model: 'cheap' })).status, 200);
    assert.equal(seen.auth, 'Bearer real-key');
    assert.equal(meter.tabs.get('t-plain')?.usd, 0.5);
    assert.equal(meter.tabs.get('t-plain')?.tokens, 15);
});

test('tallies a stream, then stops the run at its cap', async () => {
    await open('t-stream', 0.9);
    const first = await call('t-stream', { model: 'cheap', stream: true });
    assert.match(await first.text(), /"content":"hi"/);
    assert.equal(meter.tabs.get('t-stream')?.usd, 1);
    assert.equal((await call('t-stream', { model: 'cheap', stream: true })).status, 402);
});

test('a raised cap lets the run go on', async () => {
    await open('t-raise', 0.4);
    await call('t-raise', { model: 'cheap' });
    assert.equal((await call('t-raise', { model: 'cheap' })).status, 402);
    await fetch(`http://127.0.0.1:${port(meter.admin)}/tabs/t-raise/raise`, { method: 'POST', headers: { 'x-meter-secret': 's3' }, body: '{"addUsd":1}' });
    assert.equal((await call('t-raise', { model: 'cheap' })).status, 200);
});

test('the admin port wants the secret', async () => {
    const answer = await fetch(`http://127.0.0.1:${port(meter.admin)}/tabs/t-plain`);
    assert.equal(answer.status, 401);
});

test('only chat completions pass', async () => {
    const answer = await fetch(`http://127.0.0.1:${port(meter.proxy)}/v1/embeddings`, { method: 'POST' });
    assert.equal(answer.status, 404);
});

const tabOf = (over: Partial<Tab>): Tab => ({ token: 't', run: 'r', capUsd: 1, capTokens: 1e9, usd: 0, tokens: 0, calls: 0, ...over });

test('a call may only use what is left, by money and by tokens', () => {
    assert.equal(outputCap(tabOf({ usd: 0.5 }), model), 100);
    assert.equal(outputCap(tabOf({ capUsd: 1, usd: 0.99998 }), model), 10);
    assert.equal(outputCap(tabOf({ capTokens: 1000, tokens: 990 }), { ...model, out: 0 }), 10);
    assert.equal(outputCap(tabOf({ usd: 2 }), model), 1);
});

test('the cap reaches the upstream request', async () => {
    await open('t-clamp', 0.00002);
    await call('t-clamp', { model: 'cheap', max_tokens: 5000 });
    assert.equal(seen.body?.max_tokens, 10);
    await open('t-default', 1);
    await call('t-default', { model: 'cheap' });
    assert.equal(seen.body?.max_tokens, model.output);
});

test('calls at the same time cannot spend the same money', async () => {
    await open('t-parallel', 0.00025);
    let release = () => {};
    gate = new Promise((done) => (release = done));
    const first = call('t-parallel', { model: 'cheap' });
    await new Promise((done) => setTimeout(done, 100));
    const second = await call('t-parallel', { model: 'cheap', messages: [{ role: 'user', content: 'x'.repeat(300) }] });
    assert.deepEqual([second.status, second.headers.get('retry-after')], [429, '5']);
    release();
    gate = null;
    assert.equal((await first).status, 200);
});

test('a stream that breaks off is charged for what came, not for nothing', async () => {
    await open('t-broken', 1);
    breaking = true;
    await call('t-broken', { model: 'cheap', stream: true }).then((a) => a.text()).catch(() => '');
    breaking = false;
    const usd = meter.tabs.get('t-broken')?.usd ?? 0;
    assert.ok(usd > 0.002 && usd < 0.003, `${usd}`);
});

test('nothing that picks another model or adds a paid extra gets through', async () => {
    await open('t-fields', 1);
    await call('t-fields', { model: 'cheap', models: ['dear'], plugins: [{ id: 'web' }], provider: { order: ['x'] }, route: 'fallback', temperature: 0.2, messages: [] });
    assert.deepEqual(Object.keys(seen.body ?? {}).toSorted(), ['max_tokens', 'messages', 'model', 'temperature']);
});

test('a tab reopened after a restart starts from what was spent', async () => {
    await fetch(`http://127.0.0.1:${port(meter.admin)}/tabs`, {
        method: 'POST',
        headers: { 'x-meter-secret': 's3' },
        body: JSON.stringify({ token: 't-seed', run: 'r', capUsd: 1, capTokens: 1e9, usd: 1, tokens: 7 }),
    });
    assert.equal((await call('t-seed', { model: 'cheap' })).status, 402);
});

test('a daily tab starts the next day from nothing', () => {
    const tab = tabOf({ daily: true, day: '2026-11-07', usd: 1, tokens: 9, calls: 2 });
    roll(tab, '2026-11-07');
    assert.equal(tab.usd, 1);
    roll(tab, '2026-11-08');
    assert.deepEqual([tab.usd, tab.tokens, tab.calls, tab.day], [0, 0, 0, '2026-11-08']);
    const plain = tabOf({ usd: 1 });
    roll(plain, '2026-11-08');
    assert.equal(plain.usd, 1);
});

test('a rotated daily tab is retired; tabs opened by hand stay', () => {
    const kept = [tabOf({ token: 'old', daily: true, usd: 0.4 }), tabOf({ token: 'job' })];
    const tabs = restore([tabOf({ token: 'new', daily: true })], kept);
    assert.deepEqual([...tabs.keys()].sort(), ['job', 'new']);
});

test('declared tabs take caps from config and tallies from the last run', () => {
    const kept = [tabOf({ token: 'cdu', capUsd: 1, usd: 0.7, daily: true, day: '2026-11-07' }), tabOf({ token: 'job' })];
    const tabs = restore([tabOf({ token: 'cdu', capUsd: 5, daily: true })], kept);
    assert.deepEqual([tabs.get('cdu')?.capUsd, tabs.get('cdu')?.usd, tabs.get('cdu')?.day], [5, 0.7, '2026-11-07']);
    assert.ok(tabs.has('job'));
});

test('an allowance survives a restart and refills at midnight', async () => {
    const statePath = path.join(mkdtempSync(path.join(tmpdir(), 'meter-')), 'tabs.json');
    let clock = Date.parse('2026-11-07T23:00:00Z');
    const declared = () => [tabOf({ token: 'cdu', capUsd: 0.4, daily: true })];
    const start = async () => {
        const m = createMeter({ upstream: `http://127.0.0.1:${port(upstream)}/v1`, key: 'k', secret: 's', models: [model], tabs: declared(), statePath, now: () => clock });
        await new Promise<void>((done) => m.proxy.listen(0, '127.0.0.1', done));
        return m;
    };
    const ask = (m: ReturnType<typeof createMeter>) =>
        fetch(`http://127.0.0.1:${port(m.proxy)}/v1/chat/completions`, { method: 'POST', headers: { authorization: 'Bearer cdu' }, body: '{"model":"cheap"}' });

    const first = await start();
    assert.equal((await ask(first)).status, 200);
    first.proxy.close();
    const second = await start();
    assert.equal((await ask(second)).status, 402);
    clock = Date.parse('2026-11-08T00:01:00Z');
    assert.equal((await ask(second)).status, 200);
    second.proxy.close();
});

test('a tab holder reads its own tab and the models, nothing more', async () => {
    await open('t-self', 2);
    await call('t-self', { model: 'cheap' });
    const read = await fetch(`http://127.0.0.1:${port(meter.proxy)}/v1/tab`, { headers: { authorization: 'Bearer t-self' } });
    assert.deepEqual(await read.json().then((t) => [t.usd, t.capUsd, t.token]), [0.5, 2, undefined]);
    const models = await fetch(`http://127.0.0.1:${port(meter.proxy)}/v1/models`, { headers: { authorization: 'Bearer t-self' } });
    assert.equal((await models.json()).data[0].id, 'cheap');
    assert.equal((await fetch(`http://127.0.0.1:${port(meter.proxy)}/v1/tab`)).status, 401);
    const raise = await fetch(`http://127.0.0.1:${port(meter.admin)}/tabs/t-self/raise`, { method: 'POST', headers: { authorization: 'Bearer t-self' }, body: '{"addUsd":9}' });
    assert.equal(raise.status, 401);
    assert.equal(meter.tabs.get('t-self')?.capUsd, 2);
});

test('the day is the UTC date', () => {
    assert.equal(dayOf(Date.parse('2026-11-07T23:59:59Z')), '2026-11-07');
});

test('passes the session id on for a warm cache, and adds no OpenRouter-only fields elsewhere', async () => {
    await open('t-headers', 1);
    await fetch(`http://127.0.0.1:${port(meter.proxy)}/v1/chat/completions`, {
        method: 'POST',
        headers: { authorization: 'Bearer t-headers', 'content-type': 'application/json', 'x-session-id': 'ses-1', 'x-other': 'no' },
        body: JSON.stringify({ model: 'cheap' }),
    });
    assert.equal(seen.session, 'ses-1');
    assert.equal(seen.body?.usage, undefined);
});

test('what a stint spends is told apart', async () => {
    await open('t-stints', 9);
    const spend = (stint: string) => fetch(`http://127.0.0.1:${port(meter.proxy)}/v1/chat/completions`, {
        method: 'POST', headers: { authorization: 'Bearer t-stints', 'x-cdu-stint': stint }, body: '{"model":"cheap"}',
    });
    for (const stint of ['one', 'two', 'one']) await (await spend(stint)).text();
    assert.deepEqual(meter.tabs.get('t-stints')?.stints, { two: 0.5, one: 1 });
});

test('a refusal that will not pass by itself is remembered without the key, until something succeeds', async () => {
    await open('t-trouble', 9);
    const trouble = async () => (await (await fetch(`http://127.0.0.1:${port(meter.proxy)}/v1/tab`, { headers: { authorization: 'Bearer t-trouble' } })).json()).trouble;
    refusing = { status: 429, message: 'slow down' };
    assert.equal((await call('t-trouble', { model: 'cheap' })).status, 429);
    assert.equal(await trouble(), null);
    refusing = { status: 403, message: 'The subscription of real-key has ended' };
    const answer = await call('t-trouble', { model: 'cheap' });
    assert.deepEqual([answer.status, (await answer.json()).error.message], [403, 'The subscription of … has ended']);
    const { status, text, since } = await trouble();
    assert.deepEqual([status, text, typeof since], [403, 'The subscription of … has ended', 'number']);
    refusing = null;
    await call('t-trouble', { model: 'cheap' });
    assert.equal(await trouble(), null);
});
