import { existsSync, mkdirSync, rmSync } from 'node:fs';
import path from 'node:path';
import { must, run } from './exec.ts';

export interface HubOptions {
    dir: string;
    scratch: string;
    origin: string;
    base: string;
}

const FirstFetchMs = 15 * 60_000;
const Credentials = ['-c', 'credential.https://github.com.helper=', '-c', 'credential.https://github.com.helper=!gh auth git-credential'];

const Quiet = () => ({ ...process.env, GIT_TERMINAL_PROMPT: '0' });

export class Hub {
    readonly dir: string;
    private readonly options: HubOptions;
    private chain: Promise<unknown> = Promise.resolve();
    private bundles = 0;

    constructor(options: HubOptions) {
        this.dir = options.dir;
        this.options = options;
    }

    async ensure() {
        mkdirSync(this.options.scratch, { recursive: true, mode: 0o700 });
        if (existsSync(this.dir)) await run('find', [this.dir, '-name', '*.lock', '-type', 'f', '-delete']);
        if (!existsSync(path.join(this.dir, 'HEAD'))) {
            await must('git', ['init', '-q', '--bare', this.dir]);
            await this.git('remote', 'add', 'origin', this.options.origin);
        }
        await this.git('remote', 'set-url', 'origin', this.options.origin);
        const fetched = await this.fetch(FirstFetchMs).then(() => null, (error) => error);
        if (fetched && !(await this.sha(`refs/remotes/origin/${this.options.base}`))) throw fetched;
    }

    refresh() {
        return this.fetch();
    }

    private fetch(withinMs?: number) {
        return this.alone(() => must('git', ['-C', this.dir, ...Credentials, 'fetch', '-q', '--prune', 'origin'], { env: Quiet(), withinMs }));
    }

    async sha(ref: string): Promise<string | null> {
        const ran = await run('git', ['-C', this.dir, 'rev-parse', '--verify', '--quiet', `${ref}^{commit}`]);
        return ran.code === 0 ? ran.stdout.trim() : null;
    }

    onGitHub(branch: string) {
        return this.sha(`refs/remotes/origin/${branch}`);
    }

    async contains(commit: string, within: string): Promise<boolean> {
        return (await run('git', ['-C', this.dir, 'merge-base', '--is-ancestor', commit, within])).code === 0;
    }

    async keep(branch: string, bundled: (file: string) => Promise<void>) {
        const file = path.join(this.options.scratch, `${process.pid}-${++this.bundles}.bundle`);
        try {
            await bundled(file);
            await this.alone(() => this.git('fetch', '-q', file, `+refs/heads/${branch}:refs/heads/${branch}`));
        } finally {
            rmSync(file, { force: true });
        }
    }

    push(branch: string, over: string | null) {
        const ref = `refs/heads/${branch}`;
        return this.alone(() => this.git(...Credentials, 'push', '-q', `--force-with-lease=${ref}:${over ?? ''}`, 'origin', `${ref}:${ref}`));
    }

    private git(...args: string[]) {
        return must('git', ['-C', this.dir, ...args], { env: Quiet() });
    }

    private alone<T>(job: () => Promise<T>): Promise<T> {
        const next = this.chain.then(job);
        this.chain = next.catch(() => {});
        return next;
    }
}
