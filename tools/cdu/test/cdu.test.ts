import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { test } from 'node:test';
import { Book } from '../src/book.ts';
import { asks, Cdu, compose, CutOff, emailOf, landed, type Mind, refused, Store, type Turn } from '../src/cdu.ts';
import { must } from '../src/exec.ts';
import { Feed } from '../src/feed.ts';
import { Tide } from '../src/tide.ts';
import { FakeGitHub, git, Me, world } from './fixture.ts';

class FakeMind implements Mind {
    readonly model = 'fake';
    heard: string[] = [];
    minds: (string | undefined)[] = [];
    souls: string[] = [];
    next: (repo: string, book: string) => Promise<string> = async () => 'Done.';
    events: Record<string, unknown>[] = [];
    startedOver = 0;
    repo = '';
    book = '';

    async think(text: string, onEvent: (e: Record<string, unknown>) => void, model?: string) {
        this.heard.push(text);
        this.minds.push(model);
        onEvent({ type: 'tool_execution_start', toolName: 'bash', args: { command: 'dotnet build' } });
        this.events.splice(0).forEach(onEvent);
        return this.next(this.repo, this.book);
    }

    async resoul(soul: string) {
        this.souls.push(soul);
    }

    async startOver() {
        this.startedOver++;
    }
}

const foldFailure = { type: 'compaction_end', reason: 'threshold', aborted: false, errorMessage: 'Auto-compaction failed: Summarization failed: generation hit the token cap and the summary is incomplete' };

async function setup(statePath?: string) {
    const w = await world();
    const github = new FakeGitHub();
    const tide = new Tide({ repo: w.repo, origin: w.origin, github, now: () => Date.parse('2026-11-08T12:00:00Z') });
    await tide.ensure();
    const book = new Book(path.join(w.root, 'book'), path.join(import.meta.dirname, '..', 'book'));
    await book.ensure();
    const mind = new FakeMind();
    mind.repo = w.repo;
    mind.book = book.dir;
    let spent = 0;
    const make = (store = new Store(statePath)) => new Cdu({
        mind, tide, book, store, lines: new Feed(), news: new Feed(),
        allowance: async () => ({ usd: spent, capUsd: 5 }),
        models: [
            { id: 'free-one', label: 'free preview', tier: 'free', in: 0, out: 0 },
            { id: 'big-one', label: 'capable', tier: 'capable', in: 1, out: 4 },
        ],
    });
    return { ...w, github, tide, book, mind, cdu: make(), make, spend: (usd: number) => (spent += usd) };
}

const denise = { id: 'p-denise', name: 'Denise' };
const done = async (cdu: Cdu, turn: Turn) => {
    await cdu.idle();
    return cdu.turn(turn.id) as Turn;
};

test('a turn: the CDU hears who speaks, commits as them, and its reply is news for them', async () => {
    const s = await setup();
    s.mind.next = async (repo, book) => {
        writeFileSync(path.join(repo, 'fix.txt'), 'fixed');
        await git(repo, 'add', '-A');
        await must('git', ['-C', repo, 'commit', '-q', '-m', 'fix: the thing']);
        writeFileSync(path.join(book, 'people', 'denise.md'), 'Denise wants fewer timeouts.');
        s.spend(0.25);
        return 'I moved the Forms a little.\n\nShall I go further?';
    };
    const turn = await done(s.cdu, s.cdu.talk(denise, 'The timeouts are killing us.'));
    assert.equal(turn.status, 'done');
    assert.equal(turn.asked, true);
    assert.equal(turn.usd, 0.25);
    assert.deepEqual(turn.commits.map((c) => [c.subject, c.author]), [['fix: the thing', 'Denise']]);
    assert.match(s.mind.heard[0], /^Denise, a Cytheurgist, hands you work:\n\nThe timeouts are killing us\.$/);
    assert.equal(await must('git', ['-C', s.repo, 'config', 'user.email']), emailOf(denise));
    assert.match(await git(s.book.dir, 'log', '-1', '--format=%s'), /^after Denise: The timeouts/);
    const [replied] = s.cdu.news.after(0);
    assert.equal(replied.kind, 'replied');
    assert.deepEqual(replied.data?.to, denise);
    assert.equal(replied.data?.asked, true);
    assert.deepEqual(s.cdu.lines.after(0).map((l) => l.kind), ['heard', 'tool']);
});

test('turns run one at a time, in order', async () => {
    const s = await setup();
    const order: string[] = [];
    s.mind.next = async () => {
        order.push(s.mind.heard.at(-1) ?? '');
        await new Promise((r) => setTimeout(r, 10));
        return 'ok';
    };
    s.cdu.talk(denise, 'one');
    s.cdu.talk({ id: 'p-justin', name: 'Justin' }, 'two', 'answer');
    await s.cdu.idle();
    assert.equal(order.length, 2);
    assert.match(order[0], /Denise.*hands you work:\n\none/s);
    assert.match(order[1], /Justin.*answers you:\n\ntwo/s);
});

test('a fall-over is a failed turn, and what it should have heard waits for the next one', async () => {
    const s = await setup();
    s.mind.next = async (repo) => {
        writeFileSync(path.join(repo, 'a.txt'), 'a');
        await git(repo, 'add', '-A');
        await must('git', ['-C', repo, 'commit', '-q', '-m', 'feat: a']);
        return 'ok';
    };
    await done(s.cdu, s.cdu.talk(denise, 'make a'));
    await s.cdu.tideOut();
    s.github.judge(1, 'CLOSED');
    await s.cdu.watch();
    s.mind.next = async () => {
        throw new Error('bash temp file vanished');
    };
    const failed = await done(s.cdu, s.cdu.talk(denise, 'are you there'));
    assert.equal(failed.status, 'failed');
    assert.match(failed.error ?? '', /temp file/);
    s.mind.next = async () => 'here';
    await done(s.cdu, s.cdu.talk(denise, 'now?'));
    assert.match(s.mind.heard.at(-1) ?? '', /While you slept:\n(- .*\n)*- The One closed PR #1 "feat: a" without merging\. It's kept as drowned\/2026-11-08-pr1/);
    assert.match(s.mind.heard.at(-1) ?? '', /Your trunk went out with the tide: PR #1/);
});

test('a verdict is news once, journaled, and the trunk is master again', async () => {
    const s = await setup();
    s.mind.next = async (repo) => {
        writeFileSync(path.join(repo, 'a.txt'), 'a');
        await git(repo, 'add', '-A');
        await must('git', ['-C', repo, 'commit', '-q', '-m', 'feat: a']);
        return 'ok';
    };
    await done(s.cdu, s.cdu.talk(denise, 'make a'));
    await s.cdu.tideOut();
    await s.merge('cdu/tide');
    await s.land('a.txt', 'a, reviewed', 'fix: review of #1');
    s.github.judge(1, 'MERGED');
    await s.cdu.watch();
    await s.cdu.watch();
    const verdicts = s.cdu.news.after(0).filter((n) => n.kind === 'merged');
    assert.equal(verdicts.length, 1);
    assert.equal(verdicts[0].data?.number, 1);
    assert.deepEqual((await git(s.book.dir, 'log', '-2', '--format=%s')).split('\n').reverse().map((l) => l.slice(0, 30)), ['journal: The One merged PR #1 ', 'journal: Others landed these o']);
    assert.deepEqual(await s.tide.ahead(), []);
    await done(s.cdu, s.cdu.talk(denise, 'anything new?'));
    assert.match(s.mind.heard.at(-1) ?? '', /While you slept:\n(- .*\n)*- The One merged PR #1 "feat: a"\. The trunk is master again\.\n- Others landed these on master, .*: "fix: review of #1"\.$/);
});

test('what landed on master from others is told once, as a note and a fact in the journal', async () => {
    const s = await setup();
    await s.land('other.txt', 'ham', 'feat(places): the ham croissant at the Café');
    await s.land('mine.txt', 'mine', 'feat: my own, back again', Me);
    await s.cdu.tideIn();
    await done(s.cdu, s.cdu.talk(denise, 'the croissant, please'));
    const fact = 'Others landed these on master, and your trunk has them now; any of them may already do something you promised: "feat(places): the ham croissant at the Café".';
    assert.equal(s.mind.heard[0], `Denise, a Cytheurgist, hands you work:\n\nthe croissant, please\n\nWhile you slept:\n- ${fact}`);
    assert.match(readFileSync(path.join(s.book.dir, 'journal.md'), 'utf8'), new RegExp(`- 2\\d{3}-\\d\\d-\\d\\d \\d\\d:\\d\\d UTC: ${fact.replace(/[.()]/g, '\\$&')}\n`));
    await s.cdu.tideIn();
    await done(s.cdu, s.cdu.talk(denise, 'and now?'));
    assert.equal(s.mind.heard[1], 'Denise, a Cytheurgist, hands you work:\n\nand now?');
});

test('nothing landed, nothing said', async () => {
    const s = await setup();
    const result = await s.cdu.tideIn();
    assert.deepEqual(result, { kind: 'rebased', ahead: 0, landed: [] });
    await done(s.cdu, s.cdu.talk(denise, 'hello'));
    assert.equal(s.mind.heard[0], 'Denise, a Cytheurgist, hands you work:\n\nhello');
    assert.doesNotMatch(readFileSync(path.join(s.book.dir, 'journal.md'), 'utf8'), /Others landed/);
});

test('what landed is told newest first, a dozen at most, each subject clipped', () => {
    assert.equal(landed([]), null);
    const commits = Array.from({ length: 14 }, (_, i) => ({ sha: `s${i}`, subject: `fix: ${i}`, author: 'Tim' }));
    commits[13].subject = `feat: ${'x'.repeat(100)}`;
    const told = landed(commits) ?? '';
    assert.match(told, new RegExp(`: "feat: ${'x'.repeat(74)}…"; "fix: 12"; `));
    assert.match(told, /"fix: 2"; and 2 more\.$/);
    assert.doesNotMatch(told, /"fix: 1"/);
});

test('a reset leaves a reset-event record in state.json', async () => {
    const statePath = path.join((await import('node:os')).tmpdir(), `state-${Date.now()}.json`);
    const s = await setup(statePath);
    s.mind.next = async (repo) => {
        writeFileSync(path.join(repo, 'a.txt'), 'a');
        await git(repo, 'add', '-A');
        await must('git', ['-C', repo, 'commit', '-q', '-m', 'feat: a']);
        return 'ok';
    };
    await done(s.cdu, s.cdu.talk(denise, 'make a'));
    await s.cdu.tideOut();
    await s.merge('cdu/tide');
    s.github.judge(1, 'MERGED');
    await s.cdu.watch();
    const state = JSON.parse(readFileSync(statePath, 'utf8'));
    assert.equal(state.resets.length, 1);
    assert.equal(state.resets[0].pr, 1);
    assert.equal(state.resets[0].state, 'MERGED');
    assert.equal(typeof state.resets[0].at, 'number');
});

test('only the latest resets are kept', async () => {
    const statePath = path.join((await import('node:os')).tmpdir(), `state-kept-${Date.now()}.json`);
    writeFileSync(statePath, JSON.stringify({ resets: Array.from({ length: 10 }, (_, i) => ({ pr: 100 + i, state: 'MERGED', at: i })) }));
    const s = await setup(statePath);
    s.mind.next = async (repo) => {
        writeFileSync(path.join(repo, 'a.txt'), 'a');
        await git(repo, 'add', '-A');
        await must('git', ['-C', repo, 'commit', '-q', '-m', 'feat: a']);
        return 'ok';
    };
    await done(s.cdu, s.cdu.talk(denise, 'make a'));
    await s.cdu.tideOut();
    s.github.judge(1, 'CLOSED');
    await s.cdu.watch();
    const { resets } = await s.cdu.status();
    assert.equal(resets.length, 10);
    assert.deepEqual([resets[0].pr, resets[9].pr, resets[9].state], [101, 1, 'CLOSED']);
});

test('checks are told once per head commit', async () => {
    const s = await setup();
    s.mind.next = async (repo) => {
        writeFileSync(path.join(repo, `${Date.now()}.txt`), 'a');
        await git(repo, 'add', '-A');
        await must('git', ['-C', repo, 'commit', '-q', '-m', 'feat: a']);
        return 'ok';
    };
    await done(s.cdu, s.cdu.talk(denise, 'make a'));
    await s.cdu.tideOut();
    const pr = s.github.prs.get(1);
    assert.ok(pr);
    await s.cdu.watch();
    Object.assign(pr, { checks: 'failing', head: 'h1' });
    await s.cdu.watch();
    await s.cdu.watch();
    Object.assign(pr, { checks: 'passing', head: 'h2' });
    await s.cdu.watch();
    assert.deepEqual(s.cdu.news.after(0).filter((n) => n.kind === 'checks').map((n) => n.text), ['failing', 'passing']);
});

test('the tide coming in tells a conflict, and takes master\'s soul', async () => {
    const s = await setup();
    s.mind.next = async (repo) => {
        writeFileSync(path.join(repo, 'world.txt'), 'mine\n');
        await git(repo, 'add', '-A');
        await must('git', ['-C', repo, 'commit', '-q', '-m', 'feat: mine']);
        return 'ok';
    };
    await done(s.cdu, s.cdu.talk(denise, 'change the world'));
    await s.land('world.txt', 'theirs\n');
    await s.land('tools/cdu/soul/APPEND_SYSTEM.md', 'soul two\n');
    const result = await s.cdu.tideIn();
    assert.equal(result.kind, 'conflict');
    assert.ok(s.cdu.news.after(0).some((n) => n.kind === 'conflict'));
    assert.deepEqual(s.mind.souls, ['soul two\n']);
    await done(s.cdu, s.cdu.talk(denise, 'how did it go?'));
    const heard = s.mind.heard.at(-1) ?? '';
    assert.match(heard, /While you slept:\n- The trunk didn't rebase cleanly on master at the start of the shift, so it's as you left it\. Git said: .+$/s);
    assert.doesNotMatch(heard, /Others landed/);
    assert.doesNotMatch(readFileSync(path.join(s.book.dir, 'journal.md'), 'utf8'), /Others landed/);
});

test('state survives a restart; a turn cut off by it is failed, not lost', async () => {
    const s = await setup();
    const statePath = path.join(s.root, 'state.json');
    const store = new Store(statePath);
    store.state.turns.push({ id: 't1', from: denise, text: 'hi', kind: 'talk', status: 'working', at: 1, commits: [] });
    store.state.pr = 7;
    store.save();
    const again = s.make(new Store(statePath));
    assert.equal(again.turn('t1')?.status, 'failed');
    assert.equal(new Store(statePath).state.pr, 7);
});

test('the mind whoever spoke chose is the one that wakes; an unknown one wakes the cheapest', async () => {
    const s = await setup();
    await done(s.cdu, s.cdu.talk(denise, 'small thing', 'talk', 'free-one'));
    await done(s.cdu, s.cdu.talk(denise, 'hard thing', 'talk', 'big-one'));
    await done(s.cdu, s.cdu.talk(denise, 'odd thing', 'talk', 'nonsense'));
    assert.deepEqual(s.mind.minds, ['free-one', 'big-one', undefined]);
    assert.deepEqual((await s.cdu.status()).models.map((m) => m.tier), ['free', 'capable']);
});

test('a mind the upstream refuses comes off the list, and whoever picks it next wakes the default', async () => {
    const s = await setup();
    s.mind.next = async () => {
        throw new Error('400: {"type":"server_error","message":"Model big-one isn\'t included in OpenCode Go. See the models it includes at https://opencode.ai/console/go."}');
    };
    const failed = await done(s.cdu, s.cdu.talk(denise, 'build it', 'talk', 'big-one'));
    assert.equal(failed.status, 'failed');
    assert.deepEqual((await s.cdu.status()).models.map((m) => m.id), ['free-one']);
    assert.ok(s.cdu.lines.after(0).some((l) => l.kind === 'status' && /big-one would not wake/.test(l.text)));
    s.mind.next = async () => 'Built.';
    const again = await done(s.cdu, s.cdu.talk(denise, 'build it', 'talk', 'big-one'));
    assert.equal(again.status, 'done');
    assert.equal(s.mind.minds.at(-1), undefined);
});

test('a spent allowance, a busy upstream or a broken build takes no mind off the list', async () => {
    assert.equal(refused('410: {"type":"ModelDeprecated","message":"Model beam-free has been deprecated."}', 'beam-free'), true);
    assert.equal(refused('403: {"error":"model not allowed: big-one"}', 'big-one'), true);
    assert.equal(refused('429: {"type":"GoUsageLimitError","message":"OpenCode Go usage limit reached"}', 'big-one'), false);
    assert.equal(refused('402: {"message":"allowance spent for today"}', 'big-one'), false);
    assert.equal(refused('400: {"message":"Prompt too long"}', 'big-one'), false);
    const s = await setup();
    s.mind.next = async () => {
        throw new Error('429: {"type":"GoUsageLimitError","message":"OpenCode Go usage limit reached for big-one"}');
    };
    await done(s.cdu, s.cdu.talk(denise, 'build it', 'talk', 'big-one'));
    assert.deepEqual((await s.cdu.status()).models.map((m) => m.id), ['free-one', 'big-one']);
});

test('cut off before a word for want of room, it starts over with an empty head and answers', async () => {
    const s = await setup();
    s.mind.next = async () => 'The kamidana note is stored nowhere.';
    await done(s.cdu, s.cdu.talk(denise, 'where is the kamidana note?', 'ask'));
    let tries = 0;
    s.mind.next = async () => {
        if (tries++ === 0) throw new CutOff('cut off before it said a word');
        return 'The mixer checklist is not stored either.';
    };
    const turn = await done(s.cdu, s.cdu.talk({ id: 'p-justin', name: 'Justin' }, 'and the mixer checklist?', 'ask'));
    assert.equal(turn.status, 'done');
    assert.equal(turn.reply, 'The mixer checklist is not stored either.');
    assert.equal(s.mind.startedOver, 1);
    assert.equal(s.mind.heard.length, 3);
    assert.match(s.mind.heard[2], /^Justin, a Cytheurgist, asks you a question:\n\nand the mixer checklist\?\n\nWhile you slept:\n- Your working memory filled up and could not be folded any more, so you woke with it empty\./);
    assert.match(s.mind.heard[2], /The last thing you said was to Denise: "The kamidana note is stored nowhere\."/);
    assert.ok(s.cdu.lines.after(0).some((l) => l.kind === 'status' && /starts over/.test(l.text)));
    assert.equal(s.cdu.news.after(0).at(-1)?.kind, 'replied');
});

test('cut off again after starting over, the turn fails once and does not loop', async () => {
    const s = await setup();
    s.mind.next = async () => {
        throw new CutOff('cut off before it said a word');
    };
    const turn = await done(s.cdu, s.cdu.talk(denise, 'anything?', 'ask'));
    assert.equal(turn.status, 'failed');
    assert.match(turn.error ?? '', /cut off/);
    assert.equal(s.mind.startedOver, 1);
    assert.equal(s.mind.heard.length, 2);
});

test('a fold that fails mid-turn lets the turn answer, then the next waking starts over', async () => {
    const s = await setup();
    s.mind.events = [foldFailure];
    s.mind.next = async () => 'Read only: nothing is on the shared desk.';
    const turn = await done(s.cdu, s.cdu.talk(denise, 'what is on the shared desk?', 'ask'));
    assert.equal(turn.status, 'done');
    assert.equal(turn.reply, 'Read only: nothing is on the shared desk.');
    assert.equal(s.mind.startedOver, 1);
    assert.ok(s.cdu.lines.after(0).some((l) => l.kind === 'failed' && /folding failed/.test(l.text)));
    s.mind.next = async () => 'ok';
    await done(s.cdu, s.cdu.talk(denise, 'thanks', 'answer'));
    assert.match(s.mind.heard.at(-1) ?? '', /While you slept:\n- Your working memory filled up .*The last thing you said was to Denise: "Read only: nothing is on the shared desk\."/s);
    assert.equal(s.mind.startedOver, 1);
});

test('a question is in the last paragraph', () => {
    assert.equal(asks('Did it.\n\nWant more?'), true);
    assert.equal(asks('Why? Because.\n\nDone.'), false);
    assert.equal(asks(''), false);
});

test('compose without notes is just who speaks and what they say', () => {
    const turn: Turn = { id: 'x', from: denise, text: 'hello', kind: 'talk', status: 'queued', at: 0, commits: [] };
    assert.equal(compose(turn, []), 'Denise, a Cytheurgist, hands you work:\n\nhello');
    assert.equal(compose({ ...turn, kind: 'ask' }, []), 'Denise, a Cytheurgist, asks you a question:\n\nhello');
    assert.equal(emailOf({ id: 'x', name: 'Anne-Marie de Vries' }), 'anne.marie.de.vries@cytheurgists.proompting.party');
});
