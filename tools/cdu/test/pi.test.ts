import assert from 'node:assert/strict';
import { test } from 'node:test';
import { CutOff } from '../src/cdu.ts';
import { piModels, replyOf, type Session, think } from '../src/pi.ts';

const base = { meterUrl: 'http://cdu-meter:8788/v1', tabEnv: 'CDU_METER_TAB' };

test('models of its own become one Meter provider, keyed by the tab', () => {
    const { providers } = piModels({ ...base, models: [{ id: 'lfm2.5:latest', label: 'local', in: 0, out: 0, context: 32000, output: 4096 }] });
    const meter = providers.meter as { baseUrl: string; apiKey: string; models: { id: string }[] };
    assert.deepEqual([meter.baseUrl, meter.apiKey, meter.models[0].id], ['http://cdu-meter:8788/v1', '$CDU_METER_TAB', 'lfm2.5:latest']);
});

test("a built-in provider's models are redirected to the Meter, not redefined", () => {
    const { providers } = piModels({
        ...base,
        models: [
            { id: 'kimi-k2.7-code', label: 'coder', in: 0.95, out: 4, context: 262144, output: 131072, provider: 'opencode-go' },
            { id: 'glm-5.3', label: 'careful', in: 1.4, out: 4.4, context: 1000000, output: 131072, provider: 'opencode-go' },
        ],
    });
    assert.deepEqual(Object.keys(providers), ['opencode-go']);
    assert.deepEqual(providers['opencode-go'], {
        baseUrl: 'http://cdu-meter:8788/v1',
        apiKey: '$CDU_METER_TAB',
        compat: { maxTokensField: 'max_tokens' },
        modelOverrides: { 'kimi-k2.7-code': { contextWindow: 262144, maxTokens: 131072 }, 'glm-5.3': { contextWindow: 1000000, maxTokens: 131072 } },
    });
});

const said = (stopReason: string, ...content: { type: string; text?: string }[]) => ({ type: 'message_end', message: { role: 'assistant', stopReason, content } });

function session(...events: Record<string, unknown>[]): Session {
    let listener: (event: unknown) => void = () => {};
    return {
        subscribe: (l: (event: unknown) => void) => {
            listener = l;
            return () => {
                listener = () => {};
            };
        },
        prompt: async () => events.forEach((e) => listener(e)),
    } as unknown as Session;
}

test('a reply cut off at its first token for want of room is no answer: the mind is cut off', async () => {
    const full = session({ type: 'message_end', message: { role: 'user', content: [{ type: 'text', text: 'Denise asks' }] } }, said('length'));
    await assert.rejects(think(full, 'Denise asks', () => {}), CutOff);
});

test('the reply is the last thing it said in this turn, after its tools and any recovery', async () => {
    const seen: string[] = [];
    const recovered = session(said('toolUse', { type: 'thinking' }, { type: 'toolCall' }), said('length'), { type: 'compaction_end', aborted: false }, said('stop', { type: 'thinking' }, { type: 'text', text: ' Nothing is stored. ' }));
    assert.equal(await think(recovered, 'q', (e) => seen.push(String(e.type))), 'Nothing is stored.');
    assert.deepEqual(seen, ['message_end', 'message_end', 'compaction_end', 'message_end']);
});

test('a model that refuses is a fall-over with its words; no answer at all is one too', async () => {
    await assert.rejects(think(session(said('error')), 'q', () => {}), /the model failed/);
    assert.throws(() => replyOf({ role: 'assistant', stopReason: 'error', errorMessage: "400: Model kimi-k2.7-code isn't included in OpenCode Go." }), /kimi-k2\.7-code isn't included/);
    await assert.rejects(think(session(), 'q', () => {}), /never answered/);
    assert.equal(replyOf({ role: 'assistant', stopReason: 'length', content: [{ type: 'text', text: 'Half an ans' }] }), 'Half an ans');
});
