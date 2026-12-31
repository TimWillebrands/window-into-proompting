import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { commit, shell, World } from './world.ts';

let world: World;

before(async () => {
    world = await World.make({ CDU_DATABASE_URL: 'postgresql://reader:reader-password@db/world', PARTYTOWN_TEST_CONN: 'Host=scratch' });
    await world.start();
});
after(() => world.end());

test('a stint goes from the brief to a draft pull request', async () => {
    world.answers.ticket_show = (args) => ({ text: `Ticket ${args.number}: Saturdays last all week` });
    world.script('Denise',
        { calls: [['works_ticket_show', {}]] },
        { calls: [commit('shifts.txt', 'only saturdays', 'Read day names first')] },
        { calls: [['works_hand_in', { title: 'Read day names first', body: 'Only Saturdays now. See #7 and @someone.' }]] },
        { text: 'That went well.' });
    const stint = await world.sit('build', 'Denise', { ticket: { number: 12, title: 'Saturdays last all week!', issue: 45, branch: null, pr: null } });
    assert.deepEqual([stint.branch, stint.ticket, stint.outcome], ['works/12-saturdays-last-all-week', 12, null]);

    const ended = await world.ended(stint.id);
    assert.deepEqual([ended.outcome, ended.error, ended.said, ended.pr], ['handed-in', null, 'That went well.', 101]);
    assert.deepEqual(ended.commits.map((c) => c.subject), ['Read day names first']);
    assert.deepEqual(ended.stat, { files: 1, insertions: 1, deletions: 0 });
    assert.ok(ended.usd > 0.003 && ended.usd < 0.005, `${ended.usd}`);

    const handed = await world.told('handed-in');
    assert.deepEqual([world.pr(handed).number, world.pr(handed).draft, handed.data?.ticket], [101, true, 12]);
    const pr = world.onGitHub().prs[101];
    assert.match(pr.body, /Ticket 12 at The Works, made by Denise\.\n\nCloses #45$/);
    assert.ok(!pr.body.includes('#7') && !pr.body.includes('@someone'), 'nobody is linked or called by accident');
    assert.equal(await world.pushed(stint.branch as string, '-1', '--format=%an <%ae> %cn'), 'Denise <denise@proompting.party> CDU');

    const kinds = world.news.map((e) => e.kind);
    assert.deepEqual(kinds.slice(0, 1).concat(kinds.slice(-1)), ['began', 'ended']);
    const said = world.lines.map((l) => `${l.kind}: ${l.text}`);
    assert.ok(said.includes('heard: You sit down at your desk.') && said.includes('tool: ticket_show') && said.includes('say: That went well.'), said.join('\n'));
    const own = (await world.api(`GET /stints/${stint.id}/lines?after=0`)).body;
    assert.equal(own.length, world.lines.length);
});

test('they are who the World says, with the house rules, the skills and only their own tools', () => {
    const [first] = world.asks;
    assert.match(first.system, /^You are Denise\. You fix things\./);
    assert.match(first.system, /# At work/);
    assert.match(first.system, /The rules of the house/);
    assert.match(first.system, /How the forms go/);
    assert.match(first.messages[0].content ?? '', /^You sit down at your desk\.\n\nYou're on works\/12-saturdays-last-all-week: a new branch from master\. You have about 5 minutes\./);
    assert.deepEqual(first.tools.toSorted(), [
        'edit', 'glob', 'grep', 'opencode_worktree_create', 'opencode_worktree_remove', 'read', 'shell', 'skill', 'works_hand_in', 'works_put_down', 'works_team_read', 'works_team_say', 'works_ticket_comment', 'works_ticket_file', 'works_ticket_list', 'works_ticket_show', 'write',
    ]);
});

test('the next stint on the ticket goes on in the same session, and updates the pull request', async () => {
    await world.land('elsewhere.txt', 'someone else');
    world.asks.length = 0;
    world.script('Denise', { calls: [shell('ls'), commit('shifts.txt', 'saturdays only', 'Say it better')] }, { calls: [['works_hand_in', { title: 'Better', body: 'Better.' }]] }, { text: 'Again.' });
    const stint = await world.sit('build', 'Denise', { ticket: { number: 12, title: 'Renamed', issue: null, branch: 'works/12-saturdays-last-all-week', pr: 101 }, colleagues: [] });
    const ended = await world.ended(stint.id);
    assert.deepEqual([ended.outcome, ended.pr, ended.commits.map((c) => c.subject)], ['handed-in', 101, ['Say it better']]);
    assert.ok(world.asks[0].messages.some((m) => m.content?.includes('Ticket 12: Saturdays last all week')), 'they still know what they read');
    assert.match(world.asks[1].results[0], /elsewhere\.txt/, 'what landed on master is in their checkout');
    const pr = world.onGitHub().prs[101];
    assert.deepEqual([pr.title, pr.isDraft, Object.keys(world.onGitHub().prs).length], ['Better', false, 1]);
});

test('a hand-in is refused with the reason until the work can go out', async () => {
    world.asks.length = 0;
    const handIn = { calls: [['works_hand_in', { title: 'T', body: 'B' }] as [string, Record<string, unknown>]] };
    world.script('Omar', handIn, { calls: [shell('echo x > loose.txt')] }, handIn, { calls: [shell('git add -A && git commit -qm "loose, fixes #3"')] }, handIn,
        { calls: [shell('git commit -q --amend -m "loose"; echo mine > world.txt; git commit -qam mine')] }, { calls: [shell('echo waiting; sleep 1')] }, handIn, { calls: [['works_put_down', { reason: 'conflict', needs: 'colleague' }]] }, { text: 'Oh well.' });
    const stint = await world.sit('build', 'Omar', { ticket: { number: 2, title: 'Two', issue: null, branch: null, pr: null } });
    await world.until(() => world.lines.some((l) => l.text.includes('echo waiting')), 'the pause');
    await world.land('world.txt', 'theirs');
    const ended = await world.ended(stint.id);
    const results = world.asks.flatMap((a) => a.results).filter((r) => r.includes('Not handed in'));
    assert.match(results[0], /no commits on works\/2-two/);
    assert.match(results[1], /uncommitted changes.*loose\.txt/s);
    assert.match(results[2], /says \\"fixes #3\\"/);
    assert.match(results[3], /conflicts with master in world\.txt/);
    assert.deepEqual([ended.outcome, ended.pr, ended.said], ['put-down', null, 'Oh well.']);
    assert.equal(await world.pushed('--all', '--format=%s').then((s) => s.includes('loose')), false, 'nothing went out');
});

test('the terminal gets the tab and the databases, and never the tokens', async () => {
    world.asks.length = 0;
    world.script('Ines', { calls: [shell('env')] }, { calls: [['works_put_down', { reason: 'done', needs: 'nothing' }]] }, { text: 'Bye.' });
    await world.ended((await world.sit('build', 'Ines', { ticket: { number: 3, title: 'Three', issue: null, branch: null, pr: null } })).id);
    const [env] = world.asks[1].results;
    assert.match(env, /CDU_METER_TAB=tab-of-the-service/);
    assert.match(env, /CDU_DATABASE_URL=postgresql/);
    assert.match(env, /PARTYTOWN_TEST_CONN=Host=scratch/);
    assert.doesNotMatch(env, /token-of-the-service|github-token|GH_TOKEN|CDU_TOKEN|FAKE_GITHUB/);
});

test('a secret someone says out loud is not in the transcript', async () => {
    world.script('Ines', { text: 'The tab is tab-of-the-service and the password reader-password.' }, { text: 'I said nothing.' });
    const ended = await world.ended((await world.sit('build', 'Ines', { ticket: { number: 3, title: 'Three', issue: null, branch: null, pr: null } })).id);
    assert.equal(ended.outcome, 'left');
    assert.ok(world.lines.some((l) => l.text === 'The tab is … and the password ….'));
    assert.ok(!JSON.stringify([world.lines, world.news]).includes('tab-of-the-service'));
});

test('someone who gets up without finishing is asked once, then left alone, and their work is kept', async () => {
    world.asks.length = 0;
    world.script('Pim', { calls: [shell('echo half > half.txt')] }, { text: 'I think I am done.' }, { text: 'Really.' });
    const ended = await world.ended((await world.sit('build', 'Pim', { ticket: { number: 4, title: 'Four', issue: null, branch: null, pr: null } })).id);
    assert.equal(ended.outcome, 'left');
    const nudges = world.asks.at(-1)?.messages.filter((m) => m.content?.startsWith('You got up without'));
    assert.equal(nudges?.length, 1);
    assert.deepEqual(ended.commits.map((c) => c.subject), ['wip: ticket 4, unfinished at the end of a stint']);

    world.asks.length = 0;
    world.script('Omar', { calls: [shell('cat half.txt; git status --porcelain')] }, { calls: [['works_put_down', { reason: 'r', needs: 'nothing' }]] }, { text: 'k' });
    const looked = await world.ended((await world.sit('build', 'Omar', { ticket: { number: 4, title: 'Four', issue: null, branch: null, pr: null } })).id);
    assert.match(world.asks[0].messages[0].content ?? '', /works\/4-four: a new branch from master\. What was left unfinished last time is there, not committed: half\.txt\./);
    assert.match(world.asks[1].results[0], /^half\nA {2}half\.txt/, 'a colleague goes on where they stopped');
    assert.deepEqual([looked.commits, looked.stat], [[], null], 'what they only looked at is not theirs');
});

test('what someone left lying about and threw away later is in nobody\'s history', async () => {
    const on = { ticket: { number: 5, title: 'Five', issue: null, branch: null, pr: null }, colleagues: [] };
    world.script('Pim', { calls: [shell('echo private > dump.txt; echo five > five.txt')] }, { text: 'Later.' }, { text: 'Really.' });
    await world.ended((await world.sit('build', 'Pim', on)).id);
    await world.land('meanwhile.txt', 'someone else');
    world.script('Pim', { calls: [shell('rm dump.txt; echo five! > five.txt; git add -A; git commit -qm "Add five"')] }, { calls: [['works_hand_in', { title: 'Five', body: 'Adds five.' }]] }, { text: 'Done.' });
    const ended = await world.ended((await world.sit('build', 'Pim', on)).id);
    assert.deepEqual([ended.outcome, ended.commits.map((c) => c.subject)], ['handed-in', ['Add five']]);
    const log = await world.pushed('works/5-five', '--name-only', '--format=%s');
    assert.ok(log.includes('five.txt') && log.includes('meanwhile.txt'), log);
    assert.ok(!log.includes('dump.txt') && !log.includes('wip:'), log);
});

test('unfinished work that no longer fits stays a commit, and has to be made a clean one before it goes out', async () => {
    const on = { ticket: { number: 8, title: 'Eight', issue: null, branch: null, pr: null }, colleagues: [] };
    world.script('Pim', { calls: [shell('echo mine > eight.txt')] }, { text: 'Later.' }, { text: 'Really.' });
    await world.ended((await world.sit('build', 'Pim', on)).id);
    await world.land('eight.txt', 'theirs');
    world.asks.length = 0;
    const handIn = { calls: [['works_hand_in', { title: 'Eight', body: 'b' }] as [string, Record<string, unknown>]] };
    world.script('Pim', { calls: [shell('git merge -q origin/master; echo ours > eight.txt; git add -A; git commit -qm settled')] }, handIn,
        { calls: [shell('git reset -q --soft $(git merge-base HEAD origin/master) && git commit -qm "Eight"')] }, handIn, { text: 'Done.' });
    const ended = await world.ended((await world.sit('build', 'Pim', on)).id);
    assert.ok(world.asks[0].messages.some((m) => /1 commit on it so far.*doesn't merge cleanly into it: eight\.txt/.test(m.content ?? '')));
    assert.match(world.asks[2].results[0], /is unfinished work that was put away between two sittings/);
    assert.equal(ended.outcome, 'handed-in');
    assert.ok(!(await world.pushed('works/8-eight', '--format=%s')).includes('wip:'));
});

test('a pull request from a fork with the same branch name is never taken for ours', async () => {
    world.change((hub) => Object.assign(hub.prs, { 900: { number: 900, headRefName: 'works/9-nine', state: 'OPEN', isCrossRepository: true, isDraft: true, title: 'Theirs', body: 'Not yours', comments: [], reviews: [], inline: [] } }));
    world.script('Ines', { calls: [commit('nine.txt', 'nine', 'Add nine')] }, { calls: [['works_hand_in', { title: 'Nine', body: 'Adds nine.' }]] }, { text: 'k' });
    const ended = await world.ended((await world.sit('build', 'Ines', { ticket: { number: 9, title: 'Nine', issue: null, branch: null, pr: null } })).id);
    assert.equal(ended.outcome, 'handed-in');
    assert.notEqual(ended.pr, 900);
    assert.equal(world.onGitHub().prs[900].title, 'Theirs');
});

test('a command that hangs is cut off, and the stint still ends', async () => {
    world.change((hub) => (hub.hangs = 'pr create'));
    world.asks.length = 0;
    world.script('Ines', { calls: [commit('ten.txt', 'ten', 'Add ten')] }, { calls: [['works_hand_in', { title: 'Ten', body: 'Adds ten.' }]] }, { calls: [['works_put_down', { reason: 'GitHub hangs', needs: 'nothing' }]] }, { text: 'k' });
    const ended = await world.ended((await world.sit('build', 'Ines', { ticket: { number: 10, title: 'Ten', issue: null, branch: null, pr: null } })).id);
    world.change((hub) => (hub.hangs = undefined));
    assert.match(world.asks[2].results[0], /longer than 5 seconds and was cut off; whether it got through is unknown/);
    assert.equal(ended.outcome, 'put-down');
});
