import {
    CheckBox,
    ComboBox,
    CommandButton,
    FieldRow,
    RadioButton,
    RadioGroup,
    Stack,
    TextBox,
} from '@partytown/ui';
import { useId, useState } from 'react';
import {
    useGetLlmConfigProvidersIdModels,
    useGetLlmConfigTailnets,
    usePostLlmConfigProviders,
    usePutLlmConfigProvidersId,
} from '#api/party-zone';
import type { LlmProviderEntry } from '../../../api/model/llmProviderEntry';
import {
    DECISIONS,
    type ModelKind,
    PROVIDER_TYPES,
    providerType,
    REASONING_EFFORTS,
    tiersOf,
    toggleLanguageTier,
} from './constants';
import ProviderModal from './ProviderModal';
import { DEFAULT_SHARE } from './split';

const CLAUDE_EFFORTS = REASONING_EFFORTS.filter((r) =>
    [0, 2, 3, 4].includes(r.value),
);

export default function ProviderEditor({
    kind = 'language',
    entry,
    isNew,
    onClose,
}: {
    kind?: ModelKind;
    entry: LlmProviderEntry;
    isNew: boolean;
    onClose: () => void;
}) {
    const [form, setForm] = useState<LlmProviderEntry>(entry);
    const usedById = useId();
    const handlesId = useId();

    const addMutation = usePostLlmConfigProviders({
        mutation: { onSuccess: onClose },
    });
    const updateMutation = usePutLlmConfigProvidersId({
        mutation: { onSuccess: onClose },
    });
    const models = useGetLlmConfigProvidersIdModels(entry.id ?? '', {
        query: { enabled: !!entry.id },
    });

    const configuredTailnets = useGetLlmConfigTailnets().data?.data ?? [];
    const tailnets = [
        ...new Set([
            ...configuredTailnets,
            ...(form.tailnet ? [form.tailnet] : []),
        ]),
    ];

    const set = (patch: Partial<LlmProviderEntry>) =>
        setForm((prev) => ({ ...prev, ...patch }));

    const preset = providerType(form.type);
    const isClaude = form.type === 'anthropic';
    const deciding = kind === 'decisions';
    const noun = deciding ? 'Decision Model' : 'Language Model';

    const handleTypeChange = (type: string) => {
        const next = providerType(type);
        set({
            type,
            baseUrl: next.baseUrl,
            apiKey: next.keyHint ? (form.apiKey ?? '') : null,
            tailnet: type === 'ollama' ? form.tailnet : null,
            reasoningEffort:
                type === 'anthropic' &&
                !CLAUDE_EFFORTS.some((r) => r.value === form.reasoningEffort)
                    ? 0
                    : form.reasoningEffort,
            supportedComplexities:
                type === 'anthropic'
                    ? (form.supportedComplexities ?? 1) & ~DECISIONS || 1
                    : form.supportedComplexities,
        });
    };

    const toggleComplexity = (value: number) =>
        set({
            supportedComplexities: toggleLanguageTier(
                form.supportedComplexities ?? 0,
                value,
            ),
        });

    const handleSave = () => {
        if (isNew) {
            addMutation.mutate({ data: form });
        } else {
            if (form.id) updateMutation.mutate({ id: form.id, data: form });
        }
    };

    const isPending = addMutation.isPending || updateMutation.isPending;

    return (
        <ProviderModal
            title={isNew ? `Add ${noun}` : `Edit ${noun}`}
            onClose={onClose}
            buttons={
                <>
                    <CommandButton
                        type="button"
                        isDefault
                        onClick={handleSave}
                        disabled={isPending || !form.baseUrl}
                    >
                        {isPending ? 'Saving...' : 'Save'}
                    </CommandButton>
                    <CommandButton
                        type="button"
                        onClick={onClose}
                        disabled={isPending}
                    >
                        Cancel
                    </CommandButton>
                </>
            }
        >
            <Stack gap="md">
                <FieldRow label="Type">
                    <ComboBox
                        value={form.type}
                        onChange={(e) => handleTypeChange(e.target.value)}
                        options={Object.entries(PROVIDER_TYPES)
                            .filter(
                                ([value]) => !deciding || value !== 'anthropic',
                            )
                            .map(([value, t]) => ({
                                value,
                                label: t.option,
                            }))}
                    />
                </FieldRow>

                <FieldRow label="Base URL">
                    <TextBox
                        value={form.baseUrl}
                        onChange={(e) => set({ baseUrl: e.target.value })}
                    />
                </FieldRow>

                {form.type === 'ollama' && tailnets.length > 0 && (
                    <FieldRow label="Connect via">
                        <ComboBox
                            value={form.tailnet ?? ''}
                            onChange={(e) =>
                                set({ tailnet: e.target.value || null })
                            }
                            options={[
                                { value: '', label: 'Direct' },
                                ...tailnets.map((name) => ({
                                    value: name,
                                    label: `Tailnet: ${name}`,
                                })),
                            ]}
                        />
                    </FieldRow>
                )}

                {preset.keyHint && (
                    <FieldRow label="API Key">
                        <TextBox
                            type="password"
                            value={form.apiKey ?? ''}
                            onChange={(e) =>
                                set({ apiKey: e.target.value || null })
                            }
                            placeholder={preset.keyHint}
                        />
                    </FieldRow>
                )}

                <FieldRow label="Model Name">
                    <TextBox
                        list={entry.id ? `models-list-${entry.id}` : undefined}
                        value={form.modelName ?? ''}
                        onChange={(e) =>
                            set({ modelName: e.target.value || null })
                        }
                        placeholder={deciding ? 'e.g. d1:3b' : preset.modelHint}
                    />
                    {entry.id && (
                        <datalist id={`models-list-${entry.id}`}>
                            {(models.data?.data ?? []).map((model) => (
                                <option key={model} value={model} />
                            ))}
                        </datalist>
                    )}
                </FieldRow>

                {!deciding && (form.type === 'ollama' || isClaude) && (
                    <FieldRow label="Reasoning">
                        <ComboBox
                            aria-label="Reasoning"
                            value={form.reasoningEffort ?? 0}
                            onChange={(e) =>
                                set({
                                    reasoningEffort: Number(e.target.value),
                                })
                            }
                            title={
                                isClaude
                                    ? "Claude's effort: how much it thinks before answering."
                                    : 'How long a llama.cpp model may think before answering. Less is faster, more is more deliberate.'
                            }
                            options={(isClaude
                                ? CLAUDE_EFFORTS
                                : REASONING_EFFORTS
                            ).map((r) => ({
                                value: String(r.value),
                                label: isClaude
                                    ? r.label
                                    : `${r.label} (${r.hint})`,
                            }))}
                        />
                    </FieldRow>
                )}

                <FieldRow label="Used by" controlId={usedById}>
                    <RadioGroup
                        id={usedById}
                        aria-label="Used by"
                        name="provider-used-by"
                        value={form.reserved ? 'reserved' : 'all'}
                        onValueChange={(v) =>
                            set({ reserved: v === 'reserved' })
                        }
                    >
                        <RadioButton value="all">
                            {deciding ? 'Every decision' : 'All personas'}
                        </RadioButton>
                        <RadioButton value="reserved">
                            Only personas pinned to it
                        </RadioButton>
                    </RadioGroup>
                </FieldRow>

                {!deciding && !form.reserved && (
                    <FieldRow label="Handles" controlId={handlesId}>
                        <Stack
                            as="fieldset"
                            direction="row"
                            wrap
                            align="center"
                            gap="lg"
                            rowGap="xs"
                            id={handlesId}
                            aria-label="Handles"
                            title="Which kinds of generation jobs this provider is trusted with — heavier jobs need a stronger model"
                        >
                            {tiersOf('language').map((c) => (
                                <CheckBox
                                    key={c.value}
                                    title={c.hint}
                                    checked={
                                        ((form.supportedComplexities ?? 0) &
                                            c.value) !==
                                        0
                                    }
                                    onChange={() => toggleComplexity(c.value)}
                                >
                                    {c.label}
                                </CheckBox>
                            ))}
                        </Stack>
                    </FieldRow>
                )}

                {!form.reserved && (
                    <FieldRow label="Share">
                        <TextBox
                            type="number"
                            min={1}
                            aria-label="Share"
                            value={form.share ?? DEFAULT_SHARE}
                            onChange={(e) =>
                                set({ share: Number(e.target.value) })
                            }
                            title={`Its part of the ${deciding ? 'calls' : 'personas'}, next to the other models at the same priority: 50 and 50 is half each`}
                        />
                    </FieldRow>
                )}

                {!form.reserved && (
                    <FieldRow label="Priority">
                        <TextBox
                            type="number"
                            value={form.priority ?? 0}
                            onChange={(e) =>
                                set({ priority: Number(e.target.value) })
                            }
                            title={`Lower goes first; equal priorities split ${deciding ? 'calls' : 'personas'} by share`}
                        />
                    </FieldRow>
                )}
            </Stack>
        </ProviderModal>
    );
}
