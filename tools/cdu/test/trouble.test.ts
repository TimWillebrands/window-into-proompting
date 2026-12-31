import assert from 'node:assert/strict';
import http from 'node:http';
import type { AddressInfo } from 'node:net';
import { after, before, test } from 'node:test';
import { Pulse } from '../src/pulse.ts';
import { shell, World } from './world.ts';

const Ended = 'The subscription for this workspace has ended';
let world: World;

before(async () => {
    world = await World.make({}, 5);
    world.probe = { status: 403, error: Ended };
    await world.start();
});
after(() => world.end());

test('trouble is told at the start, once, with what upstream said, and nobody sits down meanwhile', async () => {
    assert.deepEqual((await world.told('trouble')).data, { status: 403, text: Ended });
    const { status, body } = await world.api('POST /stints', world.order('build', 'Denise'));
    assert.deepEqual([status, body.code, body.error], [409, 'trouble', Ended]);
    const { trouble } = (await world.api('GET /status')).body;
    assert.deepEqual([trouble.status, trouble.text, typeof trouble.since], [403, Ended, 'number']);
    await world.until(() => world.probes > 3, 'it keeps trying');
    assert.deepEqual([world.count('trouble'), world.count('back')], [1, 0]);
});

test('when it answers again, that is news too', async () => {
    world.probe = { text: 'ok' };
    assert.deepEqual((await world.told('back')).data, {});
    assert.equal((await world.api('GET /status')).body.trouble, null);
});

test('trouble in the middle of a stint fails it truthfully; a refusal of one request does not', async () => {
    world.script('Denise', { calls: [shell('echo x > x.txt')] }, { status: 403, error: 'this input was flagged' });
    const flagged = await world.ended((await world.sit('build', 'Denise')).id);
    assert.deepEqual([flagged.outcome, flagged.error], ['failed', 'the model: this input was flagged (403)']);
    assert.equal(world.count('trouble'), 1);

    world.probe = { status: 402, error: 'Insufficient credits' };
    world.script('Denise', { status: 402, error: 'Insufficient credits' });
    const ended = await world.ended((await world.sit('build', 'Denise')).id);
    assert.deepEqual([ended.outcome, ended.error], ['failed', 'the model: Insufficient credits (402)']);
    await world.until(() => world.count('trouble') === 2, 'the second trouble');
    world.probe = { text: 'ok' };
    await world.until(() => world.count('back') === 2, 'back again');
});

test('when the day is spent the stint ends as out of money, and the next is refused as spent, without trouble', async () => {
    world.script('Denise', { calls: [shell('ls')], tokens: 6_000_000 });
    assert.equal((await world.ended((await world.sit('build', 'Denise')).id)).outcome, 'out-of-money');
    const { status, body } = await world.api('POST /stints', world.order('build', 'Denise'));
    assert.deepEqual([status, body.code], [409, 'spent']);
    assert.equal(world.count('trouble'), 2);
});

test('a Meter that comes back with another model is believed', async () => {
    let id = 'old/model';
    const meter = http.createServer((req, res) => res.end(JSON.stringify(req.url === '/models' ? { data: [{ id }] } : {})));
    await new Promise<void>((done) => meter.listen(0, '127.0.0.1', done));
    const pulse = new Pulse({ meterUrl: `http://127.0.0.1:${(meter.address() as AddressInfo).port}`, tab: 't', everyMs: 60_000, trouble: null, onChange: () => {} });
    await pulse.ready;
    assert.equal(pulse.model?.id, 'old/model');
    id = 'new/model';
    await pulse.learn();
    assert.equal(pulse.model?.id, 'new/model');
    pulse.close();
    meter.close();
});
