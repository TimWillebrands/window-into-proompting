import { mkdirSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import {
    type AgentSession,
    createAgentSession,
    createMcpExtension,
    DefaultResourceLoader,
    ModelRuntime,
    SessionManager,
} from '@earendil-works/pi-coding-agent';
import { CutOff, type Mind } from './cdu.ts';
import type { Model } from './meter.ts';

export type MeterModel = Model & { reasoning?: boolean; provider?: string; tier?: 'free' | 'small' | 'capable' };

export interface PiOptions {
    repo: string;
    agentDir: string;
    meterUrl: string;
    tabEnv: string;
    models: MeterModel[];
    model?: string;
    thinking?: 'off' | 'low' | 'medium' | 'high';
    databaseUrlEnv?: string;
    soul: string;
}

export function piModels(options: Pick<PiOptions, 'meterUrl' | 'tabEnv' | 'models'>) {
    const apiKey = `$${options.tabEnv}`;
    const providers: Record<string, unknown> = {};
    const own = options.models.filter((m) => !m.provider);
    if (own.length > 0) {
        providers.meter = {
            name: 'Meter',
            baseUrl: options.meterUrl,
            api: 'openai-completions',
            apiKey,
            compat: { supportsDeveloperRole: false, supportsStore: false },
            models: own.map((m) => ({
                id: m.id,
                name: m.label,
                reasoning: m.reasoning ?? false,
                cost: { input: m.in, output: m.out, cacheRead: 0, cacheWrite: 0 },
                contextWindow: m.context,
                maxTokens: m.output,
            })),
        };
    }
    for (const id of new Set(options.models.flatMap((m) => (m.provider ? [m.provider] : [])))) {
        const overrides = Object.fromEntries(options.models.filter((m) => m.provider === id).map((m) => [m.id, { contextWindow: m.context, maxTokens: m.output }]));
        providers[id] = { baseUrl: options.meterUrl, apiKey, compat: { maxTokensField: 'max_tokens' }, modelOverrides: overrides };
    }
    return { providers };
}

export function piMcp(databaseUrlEnv?: string) {
    if (!databaseUrlEnv) return { mcpServers: {} };
    return {
        mcpServers: {
            postgres: {
                command: 'postgres-mcp',
                args: ['--access-mode=unrestricted'],
                env: { DATABASE_URI: `\${${databaseUrlEnv}}` },
                exposure: 'direct',
                description: 'The live world database, read and write.',
            },
        },
    };
}

export async function createPiMind(options: PiOptions): Promise<Mind> {
    mkdirSync(options.agentDir, { recursive: true });
    writeFileSync(path.join(options.agentDir, 'models.json'), JSON.stringify(piModels(options), null, 2));
    writeFileSync(path.join(options.agentDir, 'mcp.json'), JSON.stringify(piMcp(options.databaseUrlEnv), null, 2));

    let soul = options.soul;
    const modelRuntime = await ModelRuntime.create({
        authPath: path.join(options.agentDir, 'auth.json'),
        modelsPath: path.join(options.agentDir, 'models.json'),
        refreshOnCreate: false,
    });
    const chosen = options.models.find((m) => m.id === options.model) ?? options.models[0];
    const model = modelRuntime.getModel(chosen.provider ?? 'meter', chosen.id);
    if (!model) throw new Error(`no model ${chosen.provider ?? 'meter'}/${chosen.id} behind the Meter`);

    const resourceLoader = new DefaultResourceLoader({
        cwd: options.repo,
        agentDir: options.agentDir,
        extensionFactories: [createMcpExtension()],
        appendSystemPromptOverride: (base) => [...base, soul],
    });
    await resourceLoader.reload();

    const { session } = await createAgentSession({
        cwd: options.repo,
        agentDir: options.agentDir,
        model,
        modelRuntime,
        thinkingLevel: options.thinking ?? 'medium',
        resourceLoader,
        sessionManager: SessionManager.continueRecent(options.repo, path.join(options.agentDir, 'sessions')),
    });
    await session.bindExtensions({});

    const wake = async (id?: string) => {
        const pick = options.models.find((m) => m.id === id) ?? chosen;
        if (session.model?.id === pick.id) return;
        const next = modelRuntime.getModel(pick.provider ?? 'meter', pick.id);
        if (next) await session.setModel(next);
    };

    return {
        get model() {
            return session.model?.id ?? chosen.id;
        },
        think: async (text, onEvent, id) => {
            await wake(id);
            return think(session, text, onEvent);
        },
        async resoul(next) {
            soul = next;
            await session.reload();
        },
        async startOver() {
            session.sessionManager.newSession({ parentSession: session.sessionFile });
            session.refreshContext();
        },
    };
}

export interface Said {
    role?: string;
    stopReason?: string;
    errorMessage?: string;
    content?: { type: string; text?: string }[];
}

export type Session = Pick<AgentSession, 'subscribe' | 'prompt'>;

export async function think(session: Session, text: string, onEvent: (event: Record<string, unknown>) => void) {
    let said: Said | undefined;
    const off = session.subscribe((event) => {
        const raw = event as unknown as Record<string, unknown>;
        const message = raw.message as Said | undefined;
        if (raw.type === 'message_end' && message?.role === 'assistant') said = message;
        onEvent(raw);
    });
    try {
        await session.prompt(text);
    } finally {
        off();
    }
    return replyOf(said);
}

export function replyOf(said: Said | undefined): string {
    if (!said) throw new Error('the model never answered');
    if (said.stopReason === 'error') throw new Error(said.errorMessage ?? 'the model failed');
    const text = (said.content ?? []).flatMap((c) => (c.type === 'text' && c.text ? [c.text] : [])).join('').trim();
    if (!text && said.stopReason === 'length') throw new CutOff('cut off before it said a word: its working memory has no room left to answer in');
    return text;
}
