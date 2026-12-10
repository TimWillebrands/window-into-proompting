import { GroupBox, Icon, Stack, Text } from '@partytown/ui';
import { useMemo, useState } from 'react';
import {
    useGetLlmConfigAssignments,
    useGetLlmConfigPersonaRoutes,
    useGetLlmConfigProviders,
    useGetLlmConfigProvidersAvailability,
    useGetPersona,
} from '#api/party-zone';
import type { LlmProviderEntry } from '../../../api/model/llmProviderEntry';
import { NARRATOR_PERSONA_ID } from '../../../lib/driver';
import { emptyEntry, handlesKind, type ModelKind } from './constants';
import ModelSplit from './ModelSplit';
import PersonaMatrix from './PersonaMatrix';
import ProviderCard from './ProviderCard';
import ProviderEditor from './ProviderEditor';

const EMPTY: Record<ModelKind, { title: string; body: string }> = {
    language: {
        title: 'Personas need a language model to speak.',
        body: 'Add one (a local server, OpenRouter or Claude) and chats can start generating.',
    },
    decisions: {
        title: 'No decision model yet, so a language model stands in.',
        body: 'Every System One call is emulated on General meanwhile, which is slower and costs more. Add a model that serves /systemone (a local server or OpenRouter).',
    },
};

export default function ModelsSection({
    kind = 'language',
    adding = false,
    onAddClosed,
}: {
    kind?: ModelKind;
    adding?: boolean;
    onAddClosed?: () => void;
}) {
    const providersQuery = useGetLlmConfigProviders();
    const routesQuery = useGetLlmConfigPersonaRoutes();
    const availabilityQuery = useGetLlmConfigProvidersAvailability({
        query: { refetchInterval: 15_000 },
    });
    const assignmentsQuery = useGetLlmConfigAssignments({
        query: { refetchInterval: 15_000 },
    });
    const personasQuery = useGetPersona();

    const providers: LlmProviderEntry[] = providersQuery.data?.data ?? [];
    const routes = routesQuery.data?.data ?? [];
    const availability = availabilityQuery.data?.data ?? [];
    const assignments = assignmentsQuery.data?.data ?? [];
    const personas = useMemo(() => {
        const data = personasQuery.data?.data;
        return (Array.isArray(data) ? data : [])
            .filter((p) => p.id !== NARRATOR_PERSONA_ID)
            .sort((a, b) => (a.name ?? '').localeCompare(b.name ?? ''));
    }, [personasQuery.data]);

    const [editing, setEditing] = useState<LlmProviderEntry | null>(null);
    const open = editing ?? (adding ? emptyEntry(kind) : null);
    const mine = providers.filter((p) => handlesKind(p, kind));
    const isNew = !open?.id;

    const refresh = () => {
        providersQuery.refetch();
        routesQuery.refetch();
        availabilityQuery.refetch();
        assignmentsQuery.refetch();
    };
    const close = () => {
        setEditing(null);
        onAddClosed?.();
        refresh();
    };
    const pinnedTo = (providerId?: string) =>
        new Set(
            routes
                .filter((r) => r.providerId === providerId)
                .map((r) => r.personaId),
        ).size;

    return (
        <Stack gap="lg" pad="lg">
            {mine.length === 0 ? (
                <GroupBox title="Models">
                    <Stack direction="row" align="center" gap="lg">
                        <Icon
                            name={kind === 'decisions' ? 'scales' : 'models'}
                            size={32}
                        />
                        <Stack gap="xs">
                            <strong>{EMPTY[kind].title}</strong>
                            <Text as="p" tone="muted">
                                {EMPTY[kind].body}
                            </Text>
                        </Stack>
                    </Stack>
                </GroupBox>
            ) : (
                <>
                    {mine.map((p) => (
                        <ProviderCard
                            key={p.id}
                            provider={p}
                            providers={providers}
                            availability={availability.find(
                                (a) => a.providerId === p.id,
                            )}
                            personaCount={pinnedTo(p.id)}
                            onEdit={() => setEditing({ ...p })}
                            onDeleted={refresh}
                            onToggled={refresh}
                        />
                    ))}
                    <ModelSplit
                        kind={kind}
                        providers={providers}
                        availability={availability}
                        assignments={assignments}
                        onSaved={refresh}
                    />
                    <PersonaMatrix
                        kind={kind}
                        personas={personas}
                        providers={providers}
                        routes={routes}
                        assignments={assignments}
                        onChanged={refresh}
                    />
                </>
            )}

            {open && (
                <ProviderEditor
                    kind={kind}
                    entry={open}
                    isNew={isNew}
                    onClose={close}
                />
            )}
        </Stack>
    );
}
