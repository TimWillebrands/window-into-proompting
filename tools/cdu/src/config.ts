import path from 'node:path';

export interface Config {
    token: string;
    bind: string;
    port: number;
    home: string;
    origin: string;
    githubRepo: string;
    base: string;
    meterUrl: string;
    meterTab: string;
    benches: number;
    benchUser: string | null;
    opencode: string;
    databaseUrl: string | null;
    testConn: string | null;
    watchMs: number;
    probeMs: number;
    callMs: number;
    tickMs: number;
}

const Bundled = path.join(import.meta.dirname, '..', 'node_modules', '.bin', 'opencode');

export function loadConfig(env: NodeJS.ProcessEnv = process.env): Config {
    const need = (name: string) => {
        const value = env[name];
        if (!value) throw new Error(`${name} is not set`);
        return value;
    };
    const number = (name: string, fallback: number) => {
        const value = Number(env[name] || fallback);
        if (!Number.isFinite(value) || value <= 0) throw new Error(`${name} is not a positive number`);
        return value;
    };
    const githubRepo = env.CDU_GITHUB_REPO || 'TimWillebrands/window-into-proompting';
    return {
        token: need('CDU_TOKEN'),
        bind: env.CDU_BIND || '0.0.0.0',
        port: Number(env.CDU_PORT ?? 8790),
        home: path.resolve(env.CDU_HOME || '/cdu'),
        origin: env.CDU_ORIGIN || `https://github.com/${githubRepo}.git`,
        githubRepo,
        base: env.CDU_BASE || 'master',
        meterUrl: (env.CDU_METER_URL || 'http://cdu-meter:8788/v1').replace(/\/$/, ''),
        meterTab: need('CDU_METER_TAB'),
        benches: number('CDU_BENCHES', 2),
        benchUser: env.CDU_BENCH_USER || null,
        opencode: env.CDU_OPENCODE || Bundled,
        databaseUrl: env.CDU_DATABASE_URL || null,
        testConn: env.PARTYTOWN_TEST_CONN || null,
        watchMs: number('CDU_WATCH_SECONDS', 60) * 1000,
        probeMs: number('CDU_PROBE_SECONDS', 600) * 1000,
        callMs: number('CDU_CALL_SECONDS', 60) * 1000,
        tickMs: number('CDU_TICK_MS', 1500),
    };
}
