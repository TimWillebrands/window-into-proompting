import {
    CheckBox,
    ComboBox,
    ControlGrid,
    type ControlGridColumn,
    GroupBox,
    Icon,
    Stack,
    StatusText,
    Swatch,
    Text,
    TextBox,
    ToolbarButton,
} from '@partytown/ui';
import { useState } from 'react';
import { usePutLlmConfigPersonaRoutesPersonaId } from '#api/party-zone';
import type { LlmProviderEntry } from '../../../api/model/llmProviderEntry';
import type { ModelAssignment } from '../../../api/model/modelAssignment';
import type { Persona } from '../../../api/model/persona';
import type { PersonaRoute } from '../../../api/model/personaRoute';
import {
    DECISIONS,
    DEPTH,
    GENERAL,
    handlesKind,
    type ModelKind,
    providerLabel,
    seriesColor,
    shortModel,
    tiersOf,
} from './constants';
import { NOBODY } from './ModelSplit';

const TAKES_TURNS = 'takes turns';

const fallbackOf = (tier: number) =>
    tier === GENERAL
        ? 'no model'
        : tier === DECISIONS
          ? 'emulation'
          : tier === DEPTH
            ? 'Voice'
            : 'General';

function PinCell({
    label,
    tier,
    providers,
    pinnedId,
    lands,
    balanced,
    disabled,
    onPin,
}: {
    label: string;
    tier: number;
    providers: LlmProviderEntry[];
    pinnedId?: string;
    lands?: LlmProviderEntry;
    balanced?: boolean;
    disabled: boolean;
    onPin: (providerId: string | undefined) => void;
}) {
    const pinned = providers.find((p) => p.id === pinnedId);
    const away = pinned && pinned.id !== lands?.id;
    const landing = lands
        ? shortModel(lands)
        : balanced
          ? TAKES_TURNS
          : fallbackOf(tier);
    const options = providers.filter(
        (p) =>
            p.id === pinnedId ||
            (p.isEnabled !== false &&
                handlesKind(p, tier === DECISIONS ? 'decisions' : 'language')),
    );
    const option = (p: LlmProviderEntry) => (
        <option key={p.id} value={p.id ?? ''}>
            {p.id === pinnedId
                ? `📌 ${shortModel(p)}${away ? ` (now ${landing})` : ''}`
                : providerLabel(p)}
        </option>
    );
    const reserved = options.filter((p) => p.reserved);
    const split = options.filter((p) => !p.reserved);

    return (
        <Stack as="span" direction="row" align="center" gap="xs">
            <Swatch size="small" colour={seriesColor(providers, lands?.id)} />
            <ComboBox
                aria-label={label}
                className="min-w-0 flex-1"
                title={
                    away
                        ? `Pinned to ${shortModel(pinned)}, which can't be used right now. On ${landing} until it's back.`
                        : pinned
                          ? `Pinned to ${pinned.modelName}`
                          : balanced
                            ? 'Every call takes the next decision model, by share'
                            : `Follows the split: ${lands?.modelName ?? landing}`
                }
                value={pinnedId ?? ''}
                disabled={disabled}
                onChange={(e) => onPin(e.target.value || undefined)}
            >
                <option value="">
                    {pinned ? 'Follow the split' : landing}
                </option>
                {reserved.length > 0 && (
                    <optgroup label="Only for pinned personas">
                        {reserved.map(option)}
                    </optgroup>
                )}
                {split.length > 0 && (
                    <optgroup label="In the split">
                        {split.map(option)}
                    </optgroup>
                )}
            </ComboBox>
            {away && <Icon name="warning" />}
        </Stack>
    );
}

const HELP: Record<ModelKind, string> = {
    language:
        'Pick a model in a cell to pin that kind of work for one persona; 📌 marks a pin.',
    decisions:
        "Pick a decision model to weigh one persona's decisions; 📌 marks a pin. Decisions about a group or a place still take turns.",
};

export default function PersonaMatrix({
    kind = 'language',
    personas,
    providers,
    routes,
    assignments,
    onChanged,
}: {
    kind?: ModelKind;
    personas: Persona[];
    providers: LlmProviderEntry[];
    routes: PersonaRoute[];
    assignments: ModelAssignment[];
    onChanged: () => void;
}) {
    const save = usePutLlmConfigPersonaRoutesPersonaId();
    const [query, setQuery] = useState('');
    const [pinnedOnly, setPinnedOnly] = useState(false);

    const tiers = tiersOf(kind);
    const ours = (r: PersonaRoute) => tiers.some((t) => t.value === r.tier);
    const allRoutesOf = (personaId?: string) =>
        routes.filter((r) => r.personaId === personaId);
    const routesOf = (personaId?: string) =>
        allRoutesOf(personaId).filter(ours);
    const assigned = (personaId: string, tier: number) =>
        assignments.find((a) => a.personaId === personaId && a.tier === tier);
    const landsOn = (personaId: string, tier: number) =>
        providers.find((p) => p.id === assigned(personaId, tier)?.providerId);
    const pinnedCount = new Set(routes.filter(ours).map((r) => r.personaId))
        .size;
    const shown = personas.filter(
        (p) =>
            p.name?.toLowerCase().includes(query.trim().toLowerCase()) &&
            (!pinnedOnly || routesOf(p.id).length > 0),
    );

    const put = (personaId: string, data: PersonaRoute[]) =>
        save.mutate({ personaId, data }, { onSuccess: onChanged });
    const busy = (personaId?: string) =>
        save.isPending && save.variables?.personaId === personaId;

    const showNobody =
        kind === 'language' && !pinnedOnly && query.trim() === '';
    const columns: ControlGridColumn[] = [
        {
            key: 'persona',
            header: 'Persona',
            width: '132px',
            rowHeader: true,
            nowrap: true,
        },
        ...tiers.map((tier) => ({
            key: String(tier.value),
            header: tier.label.replace('Character ', ''),
            title: tier.hint,
        })),
        { key: 'reset', header: '', width: '36px', align: 'end' },
    ];

    return (
        <GroupBox title="Personas">
            <Stack direction="row" wrap align="baseline" gap="md">
                <Text as="span" tone="muted">
                    {pinnedCount === 0
                        ? 'Everyone follows the split.'
                        : `${pinnedCount} of ${personas.length} ${pinnedCount === 1 ? 'has' : 'have'} a ${kind === 'decisions' ? 'decision model' : 'model'} of their own.`}
                </Text>
                {save.isError && (
                    <StatusText as="span" tone="danger" role="alert">
                        Couldn't save that change. Try again.
                    </StatusText>
                )}
            </Stack>
            <Text as="p" tone="muted">
                {HELP[kind]}
            </Text>

            <Stack direction="row" align="center" gap="lg">
                <TextBox
                    type="search"
                    aria-label="Find a persona"
                    placeholder="Find a persona..."
                    value={query}
                    onChange={(e) => setQuery(e.target.value)}
                    className="w-44"
                />
                <CheckBox
                    checked={pinnedOnly}
                    onChange={(e) => setPinnedOnly(e.target.checked)}
                >
                    Only pinned
                </CheckBox>
            </Stack>

            {shown.length === 0 && (
                <Text as="p" tone="muted">
                    {personas.length === 0
                        ? 'No personas yet.'
                        : pinnedOnly && query.trim() === ''
                          ? 'Nobody is pinned: everyone follows the split.'
                          : 'No persona matches that.'}
                </Text>
            )}

            <ControlGrid
                label="Personas"
                minWidth={kind === 'decisions' ? '320px' : '540px'}
                columns={columns}
                rows={[
                    ...shown.map((persona) => {
                        const personaId = persona.id ?? '';
                        const all = allRoutesOf(personaId);
                        const mine = all.filter(ours);
                        return {
                            id: personaId,
                            busy: busy(personaId),
                            cells: {
                                persona: (
                                    <span title={persona.name ?? undefined}>
                                        {persona.name}
                                    </span>
                                ),
                                ...Object.fromEntries(
                                    tiers.map((tier) => [
                                        String(tier.value),
                                        <PinCell
                                            key={tier.value}
                                            label={`${persona.name}: ${tier.label}`}
                                            tier={tier.value}
                                            providers={providers}
                                            pinnedId={
                                                mine.find(
                                                    (r) =>
                                                        r.tier === tier.value,
                                                )?.providerId
                                            }
                                            lands={landsOn(
                                                personaId,
                                                tier.value,
                                            )}
                                            balanced={
                                                assigned(personaId, tier.value)
                                                    ?.balanced
                                            }
                                            disabled={busy(personaId)}
                                            onPin={(providerId) => {
                                                const others = all.filter(
                                                    (r) =>
                                                        r.tier !== tier.value,
                                                );
                                                put(
                                                    personaId,
                                                    providerId
                                                        ? [
                                                              ...others,
                                                              {
                                                                  personaId,
                                                                  tier: tier.value,
                                                                  providerId,
                                                              },
                                                          ]
                                                        : others,
                                                );
                                            }}
                                        />,
                                    ]),
                                ),
                                reset: mine.length > 0 && (
                                    <ToolbarButton
                                        icon={<Icon name="undo" />}
                                        aria-label={`Put ${persona.name} back on the split`}
                                        title="Back to the split"
                                        disabled={busy(personaId)}
                                        onClick={() =>
                                            put(
                                                personaId,
                                                all.filter((r) => !ours(r)),
                                            )
                                        }
                                    />
                                ),
                            },
                        };
                    }),
                    ...(showNobody
                        ? [
                              {
                                  id: NOBODY,
                                  muted: true,
                                  title: "The narrator, memories and Places aren't one persona's work. They go to the biggest share.",
                                  cells: {
                                      persona: "Nobody's own",
                                      ...Object.fromEntries(
                                          tiers.map((tier) => {
                                              const lands = landsOn(
                                                  NOBODY,
                                                  tier.value,
                                              );
                                              return [
                                                  String(tier.value),
                                                  <Stack
                                                      as="span"
                                                      direction="row"
                                                      align="center"
                                                      gap="xs"
                                                      key={tier.value}
                                                  >
                                                      <Swatch
                                                          size="small"
                                                          colour={seriesColor(
                                                              providers,
                                                              lands?.id,
                                                          )}
                                                      />
                                                      <Stack.Item truncate>
                                                          {lands
                                                              ? shortModel(
                                                                    lands,
                                                                )
                                                              : assigned(
                                                                      NOBODY,
                                                                      tier.value,
                                                                  )?.balanced
                                                                ? TAKES_TURNS
                                                                : fallbackOf(
                                                                      tier.value,
                                                                  )}
                                                      </Stack.Item>
                                                  </Stack>,
                                              ];
                                          }),
                                      ),
                                  },
                              },
                          ]
                        : []),
                ]}
            />
        </GroupBox>
    );
}
