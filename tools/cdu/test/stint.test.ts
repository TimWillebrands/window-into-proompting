import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { run } from '../src/exec.ts';
import type { Stint } from '../src/types.ts';
import { commit, shell, World } from './world.ts';

let world: World;
const on = (number: number, over: Record<string, unknown> = {}) => ({ ticket: { number, title: `Number ${number}`, issue: null, branch: null, pr: null, ...over } });
const busy = (seconds: number) => ({ calls: [shell(`sleep ${seconds}`)] });

before(async () => {
    world = await World.make({ CDU_CALL_SECONDS: '1' });
    await world.start();
});
after(() => world.end());

test('wants the token, and says what is wrong with an order', async () => {
    assert.equal((await world.api('GET /status', undefined, 'nope')).status, 401);
    const bad = async (over: Record<string, unknown>) => (await world.api('POST /stints', world.order('build', 'Denise', over))).status;
    assert.deepEqual(await Promise.all([
        bad({ id: '../../etc' }), bad({ engineer: { id: 'a/b', name: 'A' } }), bad({ kind: 'play' }), bad({ ticket: null }), bad({ minutes: 0 }), bad({ usd: -1 }), bad(on(1, { branch: 'master' })), bad(on(1, { branch: 'works/../x' })),
    ]), Array(8).fill(400));
    assert.equal((await world.api('POST /stints', world.order('review', 'Denise'))).status, 400, 'nothing to review');
    assert.equal(world.count('began'), 0);
});

test('one stint per engineer, two benches, and an id never starts twice', async () => {
    world.script('Ada', busy(2), { text: 'x' }, { text: 'x' });
    world.script('Bob', busy(2), { text: 'x' }, { text: 'x' });
    const order = world.order('build', 'Ada', on(1));
    const twice = await Promise.all([world.api('POST /stints', order), world.api('POST /stints', order)]);
    assert.deepEqual(twice.map((t) => t.status).sort(), [200, 202]);
    assert.equal((await world.api('POST /stints', world.order('build', 'Ada', on(2)))).body.code, 'busy');
    await world.sit('build', 'Bob', on(2));
    assert.equal((await world.api('POST /stints', world.order('build', 'Cas', on(3)))).body.code, 'full');
    const { benches, model, trouble, allowance } = (await world.api('GET /status')).body;
    assert.deepEqual(benches.map((b: { name: string; stint: Stint }) => [b.name, b.stint?.ticket]), [['Ada', 1], ['Bob', 2]]);
    assert.deepEqual([model, trouble, allowance.capUsd], ['fake/model', null, 100]);
    await world.ended(order.id);
    await world.until(() => world.count('ended') === 2, 'both ended');
    const again = await world.api('POST /stints', order);
    assert.deepEqual([again.status, again.body.outcome], [200, 'left']);
    assert.equal(world.count('began'), 2);
});

test('near the end they hear how long is left, and at the end they are stopped and their work is kept', async () => {
    world.asks.length = 0;
    world.script('Cas', { calls: [shell('echo half > half.txt')] }, ...Array.from({ length: 30 }, () => busy(1)));
    const ended = await world.ended((await world.sit('build', 'Cas', { ...on(3), minutes: 0.2 })).id);
    assert.equal(ended.outcome, 'out-of-time');
    assert.ok(world.asks.at(-1)?.messages.some((m) => /^You have 1 minute left at your desk/.test(m.content ?? '')));
    assert.deepEqual(ended.commits.map((c) => c.subject.split(':')[0]), ['wip']);
});

test('at the end of the time they are stopped at once, in the middle of a command and with the warning unread', async () => {
    world.script('Cas', busy(30));
    const ended = await world.ended((await world.sit('build', 'Cas', { ...on(3), minutes: 0.1 })).id);
    assert.equal(ended.outcome, 'out-of-time');
    assert.ok((ended.endedAt as number) - ended.startedAt < 9_000);
});

test('at the end of the money they are stopped', async () => {
    world.script('Cas', { calls: [shell('ls')], tokens: 2_000_000 }, busy(30));
    const ended = await world.ended((await world.sit('build', 'Cas', { ...on(3), usd: 1.5 })).id);
    assert.deepEqual([ended.outcome, ended.usd >= 2], ['out-of-money', true]);
});

test('a colleague speaks into the running session, and not into a finished one', async () => {
    world.asks.length = 0;
    world.script('Cas', busy(2), { calls: [['works_put_down', { reason: 'told to', needs: 'nothing' }]] }, { text: 'ok' });
    const { id } = await world.sit('build', 'Cas', on(4));
    await world.until(() => world.lines.some((l) => l.data?.stint === id && l.kind === 'tool'), 'they are busy');
    assert.equal((await world.api(`POST /stints/${id}/say`, { from: 'Justin', text: 'leave the enum alone' })).status, 202);
    assert.equal((await world.ended(id)).outcome, 'put-down');
    assert.ok(world.asks[1].messages.some((m) => m.content?.startsWith('Justin says to you: leave the enum alone')));
    assert.ok(world.lines.some((l) => l.kind === 'heard' && l.text === 'Justin: leave the enum alone'));
    assert.equal((await world.api(`POST /stints/${id}/say`, { from: 'Justin', text: 'hello?' })).status, 409);
    assert.equal((await world.api('POST /stints/nobody/say', { from: 'Justin', text: 'hello?' })).status, 404);
});

test('stopping ends it at once, with everything they started', async () => {
    world.script('Cas', { calls: [shell('setsid sleep 613 > /dev/null 2>&1 & sleep 30')] });
    const { id } = await world.sit('build', 'Cas', on(4));
    await world.until(() => world.lines.some((l) => l.data?.stint === id && l.kind === 'tool'), 'they are busy');
    assert.equal((await world.api(`POST /stints/${id}/stop`)).status, 202);
    assert.equal((await world.ended(id)).outcome, 'stopped');
    assert.equal((await run('pgrep', ['-f', 'sleep 613'])).stdout, '');
    assert.equal((await world.api('POST /stints/nobody/stop')).status, 404);
});

test('a call the World answers comes back as it said; without an answer the outcome is unknown, once', async () => {
    world.asks.length = 0;
    world.answers.team_say = ({ text }) => ({ text: `In the channel: ${text}` });
    world.answers.ticket_comment = () => ({ text: 'That ticket is closed.', refused: true });
    world.answers.ticket_file = () => null;
    world.script('Cas',
        { calls: [['works_team_say', { text: 'shifts are fixed' }]] }, { calls: [['works_ticket_comment', { text: 'hm' }]] },
        { calls: [['works_ticket_file', { title: 't', body: 'b', done_when: 'd', kind: 'bug' }]] }, { calls: [['works_ticket_file', { title: 't', body: 'b', done_when: 'd', kind: 'wish' }]] },
        { calls: [['works_put_down', { reason: 'r', needs: 'another ticket', ticket: 6 }]] }, { text: 'k' });
    const { id } = await world.sit('build', 'Cas', on(5));
    assert.equal((await world.ended(id)).outcome, 'put-down');
    const results = world.asks.flatMap((a) => a.results);
    assert.equal(results[0], 'In the channel: shifts are fixed');
    assert.match(results[1], /That ticket is closed/);
    assert.match(results[2], /No answer came\. Whether it was recorded is unknown/);
    assert.match(results[3], /kind is one of: bug, feature, chore|Invalid|expected/i);
    const calls = world.news.filter((e) => e.kind === 'call' && e.data?.stint === id);
    assert.deepEqual(calls.map((c) => c.data?.tool), ['team_say', 'ticket_comment', 'ticket_file', 'put_down']);
    assert.deepEqual([calls[1].data?.args, calls[1].data?.ticket], [{ number: 5, text: 'hm' }, 5]);
    assert.deepEqual(calls[3].data?.args, { reason: 'r', needs: 'another ticket', ticket: 6 });
    assert.equal((await world.api(`POST /calls/${calls[2].data?.id}`, { text: 'late' })).status, 410);
    assert.equal((await world.api('POST /calls/nothing', { text: 'x' })).status, 404);
});

test('a review sees the pushed branch, cannot edit, and its verdict goes on the pull request', async () => {
    world.script('Ada', { calls: [commit('six.txt', 'six', 'Add six')] }, { calls: [['works_hand_in', { title: 'Six', body: 'Adds six.' }]] }, { text: 'k' });
    const built = await world.ended((await world.sit('build', 'Ada', on(6))).id);
    assert.equal(built.outcome, 'handed-in');
    world.asks.length = 0;
    world.script('Justin', { calls: [shell('cat six.txt; git log --oneline origin/master..HEAD; echo scribble > six.txt')] }, { text: 'Fine by me.' }, { calls: [['works_give_verdict', { verdict: 'approve', body: 'Ran it.' }]] },
        { calls: [['works_team_say', { text: 'six is fine' }]] }, { calls: [['works_give_verdict', { verdict: 'changes', body: 'No.' }]] }, { text: 'Good.' });
    const ended = await world.ended((await world.sit('review', 'Justin', on(6, { branch: built.branch, pr: built.pr }))).id);
    assert.deepEqual([ended.outcome, ended.commits, ended.stat, ended.pr], ['reviewed', [], null, built.pr]);
    assert.ok(!world.asks[0].tools.includes('edit') && !world.asks[0].tools.includes('write') && !world.asks[0].tools.includes('works_hand_in'));
    assert.match(world.asks[1].results[0], /^six\n\w+ Add six/);
    const pr = world.onGitHub().prs[built.pr as number];
    assert.equal(pr.isDraft, false);
    assert.match(pr.comments[0].body, /^\*\*Justin\*\* reviewed this: approved\.\n\nRan it\.\n\n<!-- the works -->$/);
    const { data } = await world.told('reviewed');
    assert.deepEqual([data?.ticket, data?.verdict, data?.body], [6, 'approve', 'Ran it.']);
    assert.ok(world.news.some((e) => e.kind === 'call' && e.data?.stint === ended.id && e.data?.tool === 'team_say'), 'what they say about it still goes out');
    assert.match(world.asks.at(-1)?.results[0] ?? '', /done here already/);
});

test('a verdict is on what they read: a commit that came in meanwhile has to be seen first', async () => {
    world.script('Ada', { calls: [commit('sixteen.txt', 'a', 'Add sixteen')] }, { calls: [['works_hand_in', { title: 'Sixteen', body: 'b' }]] }, { text: 'k' });
    const built = await world.ended((await world.sit('build', 'Ada', on(16))).id);
    world.asks.length = 0;
    const approve = { calls: [['works_give_verdict', { verdict: 'approve', body: 'Ran it.' }] as [string, Record<string, unknown>]] };
    world.script('Justin', { calls: [shell('echo looking; sleep 1')] }, approve, { calls: [shell('cat unseen.txt')] }, approve, { text: 'Good.' });
    const { id } = await world.sit('review', 'Justin', on(16, { branch: built.branch, pr: built.pr }));
    await world.until(() => world.lines.some((l) => l.data?.stint === id && l.text.includes('echo looking')), 'they are reading');
    await world.git('fetch', '-q', 'origin');
    await world.git('checkout', '-q', '-B', 'theirs', `origin/${built.branch}`);
    await world.git('commit', '-q', '--allow-empty', '-m', 'empty');
    await run('sh', ['-c', `cd ${world.desk} && echo unseen > unseen.txt && git add -A && git -c user.name=T -c user.email=t@e commit -qm unseen && git push -q origin HEAD:${built.branch}; git checkout -q master`]);
    assert.equal((await world.ended(id)).outcome, 'reviewed');
    assert.match(world.asks[2].results[0], /commits on pull request \d+ you haven't seen/);
    assert.match(world.asks[3].results[0], /unseen/);
    assert.equal(world.onGitHub().prs[built.pr as number].comments.length, 1);
});

test('a lock that git left behind when it was killed stops nobody', async () => {
    world.script('Ada', { calls: [shell('echo a > seventeen.txt; touch .git/index.lock .git/HEAD.lock')] }, { text: 'Hm.' }, { text: 'Hm.' });
    const first = await world.ended((await world.sit('build', 'Ada', on(17))).id);
    assert.deepEqual([first.outcome, first.error, first.commits.length], ['left', null, 1]);
    world.script('Ada', { calls: [shell('cat seventeen.txt; touch .git/index.lock')] }, { calls: [['works_put_down', { reason: 'r', needs: 'nothing' }]] }, { text: 'k' });
    assert.equal((await world.ended((await world.sit('build', 'Ada', on(17))).id)).error, null);
});

test('sorting starts fresh on master each time, without hands to edit', async () => {
    world.asks.length = 0;
    world.script('Justin', { calls: [['works_ticket_sort', { number: 9, decision: 'drop', reason: 'already there' }]] }, { text: 'Sorted.' });
    assert.equal((await world.ended((await world.sit('sort', 'Justin')).id)).outcome, 'sorted');
    world.script('Justin', { calls: [['works_ticket_show', {}]] }, { text: 'Nothing to do.' });
    assert.equal((await world.ended((await world.sit('sort', 'Justin')).id)).outcome, 'left');
    assert.equal(world.asks[2].messages.length, 1, 'a new session');
    assert.match(world.asks[3].results[0], /no ticket in hand/);
    assert.ok(!world.asks[0].tools.includes('edit') && world.asks[0].tools.includes('works_ticket_sort'));
});

test('looking something up ends when they told the others, and they are asked once if they did not', async () => {
    world.asks.length = 0;
    world.answers.team_say = () => ({ text: "It's in the channel." });
    world.script('Justin', { calls: [shell('ls')] }, { text: 'Port 5433, loopback only.' }, { calls: [['works_team_say', { text: '5433, only on loopback' }]] }, { text: 'Told them.' });
    assert.equal((await world.ended((await world.sit('look', 'Justin')).id)).outcome, 'told');
    assert.ok(world.asks.at(-1)?.messages.some((m) => /without telling anyone what you found/.test(m.content ?? '')));
    assert.ok(!world.asks[0].tools.includes('edit') && !world.asks[0].tools.includes('works_put_down'));
    world.script('Justin', { text: 'Hm.' }, { text: 'No idea.' });
    assert.equal((await world.ended((await world.sit('look', 'Justin')).id)).outcome, 'left');
});

test('a stint cut off by a crash is reported once, with its work kept, and nothing of it still runs', async () => {
    world.script('Ada', { calls: [shell('echo saved > crash.txt; sleep 612')] });
    const { id } = await world.sit('build', 'Ada', on(7));
    await world.until(() => world.lines.some((l) => l.data?.stint === id && l.kind === 'tool'), 'they are busy');
    await new Promise((done) => setTimeout(done, 300));
    await world.kill();
    await world.start();
    const ended = await world.ended(id);
    assert.deepEqual([ended.outcome, ended.commits.length, ended.error], ['restarted', 1, null]);
    assert.equal((await run('pgrep', ['-f', 'sleep 612'])).stdout, '');
    await world.kill();
    await world.start();
    await world.api('GET /status');
    assert.equal(world.news.filter((e) => e.kind === 'ended' && (e.data?.stint as Stint).id === id).length, 1);
});

test('every stint had exactly one beginning and one end', () => {
    const ids = (kind: string) => world.news.filter((e) => e.kind === kind).map((e) => (e.data?.stint as Stint).id).toSorted();
    assert.deepEqual(ids('ended'), ids('began'));
    assert.equal(new Set(ids('ended')).size, ids('ended').length);
});
