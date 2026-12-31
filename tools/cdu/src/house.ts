import path from 'node:path';
import type { Calls } from './calls.ts';
import { Clone } from './clone.ts';
import type { Config } from './config.ts';
import type { User } from './exec.ts';
import type { Feed } from './feed.ts';
import type { GitHub } from './github.ts';
import type { Hub } from './hub.ts';
import type { Counter } from './mcp.ts';
import type { Pulse } from './pulse.ts';
import type { Store } from './store.ts';
import type { Engineer } from './types.ts';

export interface House {
    config: Config;
    user: User | null;
    store: Store;
    news: Feed;
    lines: Feed;
    hub: Hub;
    github: GitHub;
    pulse: Pulse;
    counter: Counter;
    calls: Calls;
}

const ShortestSecret = 8;
const Passed = [
    'PATH', 'LANG', 'LC_ALL', 'TZ', 'NUGET_PACKAGES', 'npm_config_store_dir', 'DOTNET_ROOT', 'DOTNET_ROLL_FORWARD', 'DOTNET_NOLOGO', 'DOTNET_CLI_TELEMETRY_OPTOUT',
];

export const benchDir = (config: Config, engineer: string) => path.join(config.home, 'benches', engineer);
export const markOf = (config: Config, engineer?: string) => `CDU_BENCH=${path.join(config.home, 'benches', '/')}${engineer ? `${engineer}/` : ''}`;

export function emailOf(name: string): string {
    const slug = name.normalize('NFKD').replace(/\p{M}/gu, '').toLowerCase().replace(/[^a-z0-9]+/g, '.').replace(/^\.|\.$/g, '');
    return `${slug || 'someone'}@proompting.party`;
}

export function benchEnv(config: Config, engineer: Engineer): NodeJS.ProcessEnv {
    return {
        ...Object.fromEntries(Passed.flatMap((name) => (process.env[name] ? [[name, process.env[name]]] : []))),
        HOME: path.join(benchDir(config, engineer.id), 'home'),
        GIT_AUTHOR_NAME: engineer.name,
        GIT_AUTHOR_EMAIL: emailOf(engineer.name),
        GIT_COMMITTER_NAME: 'CDU',
        GIT_COMMITTER_EMAIL: 'cdu@proompting.party',
        GIT_TERMINAL_PROMPT: '0',
        CDU_METER_TAB: config.meterTab,
        CDU_BENCH: `${benchDir(config, engineer.id)}/`,
        ...(config.databaseUrl && { CDU_DATABASE_URL: config.databaseUrl }),
        ...(config.testConn && { PARTYTOWN_TEST_CONN: config.testConn }),
    };
}

export const cloneFor = (house: Pick<House, 'config' | 'user' | 'hub'>, engineer: Engineer) =>
    new Clone({ dir: benchDir(house.config, engineer.id), hub: house.hub.dir, base: house.config.base, env: benchEnv(house.config, engineer), user: house.user });

export function cleaner(config: Config): (text: string) => string {
    const password = config.databaseUrl && URL.canParse(config.databaseUrl) ? new URL(config.databaseUrl).password : null;
    const secrets = [config.databaseUrl, password, config.token, config.meterTab, process.env.GH_TOKEN].filter((s): s is string => (s?.length ?? 0) >= ShortestSecret);
    return (text) => secrets.reduce((t, secret) => t.replaceAll(secret, '…'), text);
}
