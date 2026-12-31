import { spawn } from 'node:child_process';
import { closeSync, existsSync, openSync, readdirSync, statSync } from 'node:fs';

export interface Ran {
    code: number;
    stdout: string;
    stderr: string;
}

export interface User {
    uid: number;
    gid: number;
}

export interface RunOptions {
    cwd?: string;
    env?: NodeJS.ProcessEnv;
    user?: User | null;
    into?: string;
    withinMs?: number;
}

const WithinMs = Number(process.env.CDU_COMMAND_SECONDS || 120) * 1000;
const TookTooLong = 124;

export function run(cmd: string, args: string[], options: RunOptions = {}): Promise<Ran> {
    return new Promise((resolve, reject) => {
        const file = options.into === undefined ? null : openSync(options.into, 'w', 0o600);
        const child = spawn(cmd, args, { cwd: options.cwd, env: options.env ?? process.env, stdio: ['ignore', file ?? 'pipe', 'pipe'], detached: true, ...options.user });
        if (file !== null) closeSync(file);
        let stdout = '';
        let stderr = '';
        child.stdout?.setEncoding('utf8').on('data', (d) => (stdout += d));
        child.stderr?.setEncoding('utf8').on('data', (d) => (stderr += d));
        const withinMs = options.withinMs ?? WithinMs;
        const timer = setTimeout(() => {
            try {
                process.kill(-(child.pid as number), 'SIGKILL');
            } catch {}
            resolve({ code: TookTooLong, stdout, stderr: `it took longer than ${Math.round(withinMs / 1000)} seconds and was cut off; whether it got through is unknown` });
        }, withinMs);
        child.on('error', (error) => {
            clearTimeout(timer);
            reject(error);
        });
        child.on('close', (code) => {
            clearTimeout(timer);
            resolve({ code: code ?? 1, stdout, stderr });
        });
    });
}

export async function must(cmd: string, args: string[], options: RunOptions = {}): Promise<string> {
    const ran = await run(cmd, args, options);
    if (ran.code !== 0) throw new Error(`${cmd} ${args.slice(0, 4).join(' ')}: ${(ran.stderr || ran.stdout).trim().slice(-800)}`);
    return ran.stdout.trim();
}

export async function userNamed(name: string | null): Promise<User | null> {
    if (!name) return null;
    return { uid: Number(await must('id', ['-u', name])), gid: Number(await must('id', ['-g', name])) };
}

export async function sweep(mark: string, user: User | null) {
    if (!existsSync('/proc/self/environ')) return;
    const environs = readdirSync('/proc').filter((p) => /^\d+$/.test(p) && Number(p) !== process.pid).map((p) => `/proc/${p}/environ`);
    const pattern = `^${mark.replace(/[^\w/=-]/g, '\\$&')}`;
    const { stdout } = await run('grep', ['-lszE', pattern, ...environs], { env: { PATH: process.env.PATH }, user });
    for (const [, pid] of stdout.matchAll(/^\/proc\/(\d+)\/environ$/gm)) {
        try {
            process.kill(Number(pid), 'SIGKILL');
        } catch {}
    }
}

export function clear(user: User | null) {
    if (!user || user.uid === process.getuid?.() || !existsSync('/proc/self')) return;
    for (const pid of readdirSync('/proc').filter((p) => /^\d+$/.test(p))) {
        try {
            if (statSync(`/proc/${pid}`).uid === user.uid) process.kill(Number(pid), 'SIGKILL');
        } catch {}
    }
}

export const messageOf = (error: unknown) => String(error instanceof Error ? error.message : error);
