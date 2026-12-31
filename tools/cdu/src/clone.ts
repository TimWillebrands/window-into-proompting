import { chownSync, existsSync, mkdirSync } from 'node:fs';
import path from 'node:path';
import { must, run, type User } from './exec.ts';
import type { Commit, Stat } from './types.ts';

export interface CloneOptions {
    dir: string;
    hub: string;
    base: string;
    env: NodeJS.ProcessEnv;
    user: User | null;
}

export interface Seated {
    from: string[];
    fresh: boolean;
    behind: string[];
    unfinished: string[];
}

const Ours = ['-c', 'core.hooksPath=/dev/null', '-c', 'core.fsmonitor=false'];

const lines = (text: string) => text.split('\n').filter(Boolean);

export class Clone {
    readonly repo: string;
    private readonly options: CloneOptions;

    constructor(options: CloneOptions) {
        this.options = options;
        this.repo = path.join(options.dir, 'repo');
    }

    get exists() {
        return existsSync(path.join(this.repo, '.git', 'HEAD'));
    }

    async ensure() {
        const { user, env } = this.options;
        const home = env.HOME as string;
        mkdirSync(this.options.dir, { recursive: true, mode: 0o755 });
        for (const dir of [this.repo, home]) {
            if (existsSync(dir)) continue;
            mkdirSync(dir, { mode: 0o700 });
            if (user) chownSync(dir, user.uid, user.gid);
        }
        await must('git', ['config', '--global', '--replace-all', 'safe.directory', '*'], { cwd: home, env, user });
        await this.git('init', '-q');
        await this.unlock();
        await this.git('config', 'remote.origin.url', this.options.hub);
        await this.git('config', '--replace-all', 'remote.origin.fetch', '+refs/remotes/origin/*:refs/remotes/origin/*');
        await this.tidy();
        await this.refresh();
    }

    async refresh() {
        await this.git('fetch', '-q', '--prune', '--no-tags', 'origin');
        await this.git('fetch', '-q', '--prune', '--no-tags', 'origin', '+refs/heads/works/*:refs/kept/works/*');
    }

    async unlock() {
        const { user, env } = this.options;
        await run('find', [path.join(this.repo, '.git'), '-name', '*.lock', '-type', 'f', '-delete'], { env, user });
    }

    async build(branch: string, pushed: string | null, wip: string): Promise<Seated> {
        const kept = await this.sha(`refs/kept/${branch}`);
        const theirs = await this.sha(`refs/remotes/origin/${branch}`);
        const from = kept ?? theirs;
        const onto = async (start: string) => {
            await this.git('checkout', '-q', '--no-track', '-B', branch, start);
            if (theirs && theirs !== pushed) await this.merge(theirs);
            return this.merge(this.base);
        };
        if (from && (await this.git('log', '-1', '--format=%s', from)) === wip) {
            const behind = await onto(`${from}^`);
            const start = await this.head();
            const left = await this.bringBack(from);
            if (left) return { from: [start, left], fresh: false, behind, unfinished: await this.dirty() };
        }
        const behind = await onto(from ?? this.base);
        return { from: [await this.head()], fresh: !from, behind, unfinished: [] };
    }

    private async bringBack(wip: string): Promise<string | null> {
        if ((await this.try('cherry-pick', '--no-commit', wip)).code !== 0) {
            await this.git('reset', '-q', '--hard');
            return null;
        }
        await this.git('commit', '-q', '--no-verify', '--allow-empty', '-C', wip);
        const left = await this.head();
        await this.git('reset', '-q', '--soft', 'HEAD^');
        return left;
    }

    async detach(ref: string): Promise<string> {
        await this.git('checkout', '-q', '--detach', ref);
        return this.head();
    }

    get base() {
        return `refs/remotes/origin/${this.options.base}`;
    }

    head() {
        return this.git('rev-parse', 'HEAD');
    }

    async branch(): Promise<string | null> {
        const ran = await this.try('symbolic-ref', '--quiet', '--short', 'HEAD');
        return ran.code === 0 ? ran.stdout.trim() : null;
    }

    async dirty(): Promise<string[]> {
        return lines(await this.git('status', '--porcelain'));
    }

    async conflicts(): Promise<string[]> {
        const ran = await this.try('merge-tree', '--write-tree', '--name-only', '--no-messages', 'HEAD', this.base);
        return ran.code === 0 ? [] : lines(ran.stdout).slice(1);
    }

    async changes(): Promise<boolean> {
        return (await this.try('diff', '--quiet', `${this.base}...HEAD`)).code !== 0;
    }

    async messages(): Promise<{ sha: string; text: string }[]> {
        const out = await this.git('log', '--no-merges', '--format=%H%x1f%B%x1e', 'HEAD', `^${this.base}`);
        return out.split('\x1e').map((m) => m.trim()).filter(Boolean).map((m) => ({ sha: m.slice(0, 40), text: m.slice(41) }));
    }

    async wip(branch: string, message: string, left: string | undefined): Promise<string | null> {
        if ((await this.dirty()).length > 0) {
            await this.git('add', '-A');
            const untouched = left && (await this.sha(`${left}^`)) === (await this.head()) && (await this.git('write-tree')) === (await this.git('rev-parse', `${left}^{tree}`));
            if (untouched) await this.git('reset', '-q', '--soft', left);
            else await this.git('commit', '-q', '--no-verify', '-m', message);
        }
        if ((await this.branch()) === branch) return null;
        const head = await this.head();
        if ((await this.try('merge-base', '--is-ancestor', `refs/heads/${branch}`, head)).code === 0) {
            await this.git('checkout', '-q', '-B', branch, head);
            await this.try('rebase', '--quit');
            return null;
        }
        const aside = `aside/${head.slice(0, 12)}`;
        await this.git('branch', '-f', aside, head);
        return aside;
    }

    async made(from: string[], tip: string): Promise<{ commits: Commit[]; stat: Stat | null }> {
        const range = ['--no-merges', tip, ...from.map((c) => `^${c}`), `^${this.base}`];
        const commits = lines(await this.git('log', '--reverse', '--format=%H%x1f%s', ...range)).map((l) => {
            const [sha, subject] = l.split('\x1f');
            return { sha, subject };
        });
        if (commits.length === 0) return { commits, stat: null };
        const files = new Set<string>();
        const stat = { files: 0, insertions: 0, deletions: 0 };
        for (const line of lines(await this.git('log', '--numstat', '--format=', ...range))) {
            const [added, removed, file] = line.split('\t');
            files.add(file);
            stat.insertions += Number(added) || 0;
            stat.deletions += Number(removed) || 0;
        }
        return { commits, stat: { ...stat, files: files.size } };
    }

    async holds(commit: string): Promise<boolean> {
        return (await this.try('merge-base', '--is-ancestor', commit, 'HEAD')).code === 0;
    }

    async ahead(branch: string): Promise<boolean> {
        return (await this.git('rev-list', '--count', `refs/heads/${branch}`, `^${this.base}`)) !== '0';
    }

    async bundle(branch: string, file: string) {
        const { env, user } = this.options;
        const ran = await run('git', [...Ours, '-C', this.repo, 'bundle', 'create', '-q', '-', `refs/heads/${branch}`, `^${this.base}`], { env, user, into: file });
        if (ran.code !== 0) throw new Error(`git bundle: ${ran.stderr.trim().slice(-400)}`);
    }

    async tidy() {
        for (const doing of ['merge', 'rebase', 'cherry-pick', 'revert']) await this.try(doing, '--abort');
        if (await this.sha('HEAD')) await this.git('reset', '-q', '--hard');
        await this.git('clean', '-fdq');
    }

    async sha(ref: string): Promise<string | null> {
        const ran = await this.try('rev-parse', '--verify', '--quiet', `${ref}^{commit}`);
        return ran.code === 0 ? ran.stdout.trim() : null;
    }

    private async merge(ref: string): Promise<string[]> {
        const ran = await this.try('merge', '-q', '--no-edit', ref);
        if (ran.code === 0) return [];
        const files = lines((await this.try('diff', '--name-only', '--diff-filter=U')).stdout);
        await this.try('merge', '--abort');
        return files.length > 0 ? files : [(ran.stderr || ran.stdout).trim().slice(-200)];
    }

    private git(...args: string[]) {
        const { env, user } = this.options;
        return must('git', [...Ours, '-C', this.repo, ...args], { env, user });
    }

    private try(...args: string[]) {
        const { env, user } = this.options;
        return run('git', [...Ours, '-C', this.repo, ...args], { env, user });
    }
}
