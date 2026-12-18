import { fn } from 'storybook/test';
import bentCatalogue from './bent-catalogue.mock.json';
import type {
    BentCatalogue,
    CastBentSummary,
    CduExchangeSummary,
    ChatGroupInfo,
    FreePersona,
    LlmProviderEntry,
    MemoryGraphDto,
    ModelAssignment,
    Persona,
    PersonaCarries,
    PersonaRoute,
    StanceRecord,
    WorldList,
} from './model';
import { Bent, StanceTargetKind } from './model';

export * from './party-zone';

const noopMutationResult = () => ({
    mutate: fn(),
    mutateAsync: fn().mockResolvedValue(undefined),
    isPending: false,
    isError: false,
    isSuccess: false,
    isIdle: true,
    error: null,
    data: undefined,
    reset: fn(),
    status: 'idle' as const,
    variables: undefined,
    failureCount: 0,
    failureReason: null,
    isPaused: false,
    submittedAt: 0,
    context: undefined,
});

const suspenseQueryResult = <T>(data: T) => ({
    data,
    error: null,
    isError: false,
    isPending: false,
    isLoading: false,
    isSuccess: true,
    isFetching: false,
    isFetched: true,
    isStale: false,
    isPlaceholderData: false,
    refetch: fn().mockResolvedValue({ data }),
    status: 'success' as const,
    fetchStatus: 'idle' as const,
    dataUpdatedAt: 0,
    errorUpdatedAt: 0,
    failureCount: 0,
    failureReason: null,
    isFetchedAfterMount: true,
    isInitialLoading: false,
    isLoadingError: false,
    isPaused: false,
    isRefetchError: false,
    isRefetching: false,
    promise: Promise.resolve(data),
});

const queryResult = <T>(data: T) => ({
    ...suspenseQueryResult(data),
});

export const mockPersonas: Persona[] = [
    {
        id: 'persona-1',
        name: 'Indie Hacker Girl',
        bio: 'Sharp-witted millennial. Builds fast, ships often.',
        systemPrompt: 'You are Denise, a millennial indie hacker.',
    },
    {
        id: 'persona-2',
        name: 'Shaman Agile Coach',
        bio: 'Ancient being channelling agile wisdom.',
        systemPrompt: 'You are Vlad, an immortal scrum master.',
    },
    {
        id: 'persona-3',
        name: 'CTO Skeptic',
        bio: null,
        systemPrompt: 'You are a battle-hardened CTO.',
    },
];

export const mockChatGroups: ChatGroupInfo[] = [
    {
        id: 'cg-1',
        name: 'Stealth Horticulture Standup',
        kind: 'room',
        createdAt: '2026-04-20T09:00:00Z',
    },
    {
        id: 'cg-2',
        name: 'Architecture Review',
        kind: 'room',
        createdAt: '2026-04-22T14:30:00Z',
    },
];

export const mockProviders: LlmProviderEntry[] = [
    {
        id: 'prov-1',
        type: 'ollama',
        baseUrl: 'http://localhost:11434',
        apiKey: null,
        modelName: 'llama3.2',
        supportedComplexities: 1,
        isEnabled: true,
        priority: 10,
    },
    {
        id: 'prov-2',
        type: 'openrouter',
        baseUrl: 'https://openrouter.ai/api/v1',
        apiKey: 'sk-or-…',
        modelName: 'nvidia/nemotron-3-super:free',
        supportedComplexities: 7,
        isEnabled: true,
        share: 50,
    },
    {
        id: 'prov-3',
        type: 'openrouter',
        baseUrl: 'https://openrouter.ai/api/v1',
        apiKey: 'sk-or-…',
        modelName: 'anthropic/claude-opus-5.5',
        supportedComplexities: 1,
        isEnabled: true,
        reserved: true,
    },
    {
        id: 'prov-4',
        type: 'anthropic',
        baseUrl: 'https://api.anthropic.com',
        apiKey: 'sk-ant-…',
        modelName: 'claude-haiku-5-5',
        supportedComplexities: 7,
        isEnabled: true,
        share: 50,
    },
    {
        id: 'prov-5',
        type: 'ollama',
        baseUrl: 'http://100.91.200.46:8080',
        apiKey: null,
        modelName: 'd1:3b',
        supportedComplexities: 8,
        isEnabled: true,
        share: 20,
        tailnet: 'home',
    },
    {
        id: 'prov-6',
        type: 'openrouter',
        baseUrl: 'https://openrouter.ai/api/v1',
        apiKey: 'sk-or-…',
        modelName: '~typesafe/jev-latest',
        supportedComplexities: 8,
        isEnabled: true,
        share: 80,
    },
];

export const mockPersonaRoutes: PersonaRoute[] = [
    { personaId: mockPersonas[0].id, tier: 2, providerId: 'prov-3' },
];

export const mockAssignments: ModelAssignment[] = [
    { id: '00000000-0000-0000-0000-000000000000', home: 'prov-2' },
    ...mockPersonas.map((p, i) => ({
        id: p.id ?? '',
        home: i % 2 === 0 ? 'prov-4' : 'prov-2',
    })),
].flatMap(({ id, home }) =>
    ([1, 2, 4, 8] as const).map((tier) => {
        const pinnedTo =
            mockPersonaRoutes.find((r) => r.personaId === id && r.tier === tier)
                ?.providerId ?? null;
        return {
            personaId: id,
            tier,
            providerId: pinnedTo ?? (tier === 8 ? null : home),
            pinnedTo,
            balanced: tier === 8 && !pinnedTo,
        };
    }),
);

export const mockProviderModels = [
    'llama3.2',
    'llama3.1:70b',
    'qwen2.5-coder:32b',
];

export const useGetPersonaSuspense = fn(() =>
    suspenseQueryResult({
        data: mockPersonas,
        status: 200,
        headers: new Headers(),
    }),
);

export const usePutPersonaId = fn(() => noopMutationResult());
export const useDeletePersonaId = fn(() => noopMutationResult());
export const useGetWorldsPartyIdLivesSuspense = fn(() =>
    suspenseQueryResult({
        data: mockPersonas.slice(0, 1).map((p) => ({
            personaId: p.id ?? '',
            name: p.name ?? '',
            driver: 'LLM' as const,
            chattiness: 0.5,
            busy: false,
            isPlayer: false,
            lastActivity: null,
        })),
        status: 200,
        headers: new Headers(),
    }),
);
export const usePostWorldsPartyIdResidents = fn(() => noopMutationResult());
export const useDeleteWorldsPartyIdResidentsPersonaId = fn(() =>
    noopMutationResult(),
);

export const useGetPartyIdChatGroupsSuspense = fn(() =>
    suspenseQueryResult({
        data: mockChatGroups,
        status: 200,
        headers: new Headers(),
    }),
);

export const mockMemoryGraph: MemoryGraphDto = {
    nodes: [
        { id: 'room:cg-1', kind: 'Room' },
        { id: 'msg:cg-1:42', kind: 'Message' },
        { id: 'msg:cg-1:43', kind: 'Message' },
        {
            id: 'event:ev-1',
            kind: 'Event',
            description: 'Denise pitched a stealth horticulture demo.',
            createdAt: '2026-05-10T10:00:00Z',
        },
        {
            id: 'event:ev-2',
            kind: 'Event',
            description: 'Vlad reframed the standup as a kanban.',
            createdAt: '2026-05-10T10:05:00Z',
        },
        {
            id: 'concept:horticulture',
            kind: 'Concept',
            display: 'Horticulture',
        },
        { id: 'concept:kanban', kind: 'Concept', display: 'Kanban' },
        {
            id: 'part:persona-1:00000000-0000-0000-0000-000000000000',
            kind: 'Participant',
        },
        {
            id: 'part:persona-2:00000000-0000-0000-0000-000000000000',
            kind: 'Participant',
        },
        { id: 'persona:persona-1', kind: 'Persona' },
        { id: 'persona:persona-2', kind: 'Persona' },
    ],
    links: [
        { source: 'event:ev-1', target: 'msg:cg-1:42', kind: 'ANCHORED_TO' },
        { source: 'event:ev-2', target: 'msg:cg-1:43', kind: 'ANCHORED_TO' },
        { source: 'event:ev-1', target: 'concept:horticulture', kind: 'ABOUT' },
        { source: 'event:ev-2', target: 'concept:kanban', kind: 'ABOUT' },
        {
            source: 'event:ev-1',
            target: 'part:persona-2:00000000-0000-0000-0000-000000000000',
            kind: 'ABOUT',
        },
        {
            source: 'part:persona-1:00000000-0000-0000-0000-000000000000',
            target: 'event:ev-1',
            kind: 'RECOLLECTS',
            snippet: 'you pitched horticulture to a sceptical Vlad',
            ts: '2026-05-10T10:00:01Z',
        },
        {
            source: 'part:persona-2:00000000-0000-0000-0000-000000000000',
            target: 'event:ev-2',
            kind: 'RECOLLECTS',
            snippet: "you turned Denise's pitch into a kanban",
            ts: '2026-05-10T10:05:01Z',
        },
        {
            source: 'persona:persona-1',
            target: 'part:persona-1:00000000-0000-0000-0000-000000000000',
            kind: 'HAS_PARTICIPANT',
        },
        {
            source: 'persona:persona-2',
            target: 'part:persona-2:00000000-0000-0000-0000-000000000000',
            kind: 'HAS_PARTICIPANT',
        },
    ],
};

export const useGetPartiesPartyIdMemoryGraphSuspense = fn(() =>
    suspenseQueryResult({
        data: mockMemoryGraph,
        status: 200,
        headers: new Headers(),
    }),
);

export const useGetLlmConfigProviders = fn(() =>
    queryResult({ data: mockProviders, status: 200, headers: new Headers() }),
);
export const useGetLlmConfigPersonaRoutes = fn(() =>
    queryResult({
        data: mockPersonaRoutes,
        status: 200,
        headers: new Headers(),
    }),
);
export const useGetLlmConfigAssignments = fn(() =>
    queryResult({
        data: mockAssignments,
        status: 200,
        headers: new Headers(),
    }),
);
export const usePutLlmConfigPersonaRoutesPersonaId = fn(() =>
    noopMutationResult(),
);
export const usePostLlmConfigProviders = fn(() => noopMutationResult());
export const usePutLlmConfigProvidersId = fn(() => noopMutationResult());
export const useDeleteLlmConfigProvidersId = fn(() => noopMutationResult());
export const useGetLlmConfigProvidersIdModels = fn(() =>
    queryResult({
        data: mockProviderModels,
        status: 200,
        headers: new Headers(),
    }),
);
export const useGetLlmConfigProvidersAvailability = fn(() =>
    queryResult({
        data: [
            {
                providerId: 'prov-1',
                state: 2,
                reason: 'Connection refused',
                until: null,
            },
            { providerId: 'prov-2', state: 0, reason: null, until: null },
            { providerId: 'prov-3', state: 0, reason: null, until: null },
            { providerId: 'prov-4', state: 0, reason: null, until: null },
            { providerId: 'prov-5', state: 0, reason: null, until: null },
            { providerId: 'prov-6', state: 0, reason: null, until: null },
        ],
        status: 200,
        headers: new Headers(),
    }),
);
export const useGetLlmConfigTailnets = fn(() =>
    queryResult({
        data: ['home', 'work'],
        status: 200,
        headers: new Headers(),
    }),
);

export const useGetPartyIdSuspense = fn(() =>
    suspenseQueryResult({
        data: {
            party: {
                id: 'root',
                name: 'Root Party',
                participants: [],
            },
            personaParticipants: mockPersonas,
        },
        status: 200,
        headers: new Headers(),
    }),
);
export const usePostPartyIdPrompt = fn(() => noopMutationResult());
export const usePutPartyIdParticipants = fn(() => noopMutationResult());

export const mockStances: StanceRecord[] = [
    {
        id: 'stance-2',
        valence: -0.7,
        reasoning:
            "Vlad exaggerates — you've caught him inflating three stories",
        ts: '2026-05-11T09:00:00Z',
        targetKind: StanceTargetKind.Participant,
        targetPersonaId: 'persona-2',
        targetConceptName: null,
        targetConceptDisplay: null,
        isCurrent: true,
    },
    {
        id: 'stance-1',
        valence: 0.7,
        reasoning: 'you admire how Vlad tells a story',
        ts: '2026-05-10T09:00:00Z',
        targetKind: StanceTargetKind.Participant,
        targetPersonaId: 'persona-2',
        targetConceptName: null,
        targetConceptDisplay: null,
        isCurrent: false,
    },
    {
        id: 'stance-3',
        valence: 0.8,
        reasoning: 'Lisp is elegant once it clicks',
        ts: '2026-05-11T10:00:00Z',
        targetKind: StanceTargetKind.Concept,
        targetPersonaId: null,
        targetConceptName: 'lisp',
        targetConceptDisplay: 'Lisp',
        isCurrent: true,
    },
];

export const useGetPersona = fn(() =>
    queryResult({ data: mockPersonas, status: 200, headers: new Headers() }),
);
export const useGetPersonaBents = fn(() =>
    queryResult({
        data: bentCatalogue as BentCatalogue,
        status: 200 as const,
        headers: new Headers(),
    }),
);

const castBents: CastBentSummary = {
    members: [
        {
            personaId: 'persona-2',
            name: 'Wessel Kramer',
            bent: Bent.Schizo,
            tack: Bent.Empath,
            authored: true,
            regard: 1,
            feeling: -1,
            focus: -0.6,
            leanings: { schizo: 70, empath: 45 },
        },
        {
            personaId: 'persona-3',
            name: 'Mirte de Wit',
            bent: Bent.Autist,
            tack: Bent.Unset,
            authored: false,
            regard: 0,
            feeling: 0,
            focus: 1,
            leanings: { autist: 70 },
        },
    ],
    roles: (bentCatalogue as BentCatalogue).bents.map(({ bent, role }) => ({
        bent,
        role,
        count: bent === Bent.Autist || bent === Bent.Schizo ? 1 : 0,
        overrepresented: false,
    })),
    regard: { negative: 0, neutral: 1, positive: 1 },
    feeling: { negative: 1, neutral: 1, positive: 0 },
    focus: { negative: 1, neutral: 0, positive: 1 },
    dynamics: [
        'Someone has an unusual idea and someone else can work out the details. Who will get the regulars on board?',
    ],
};

export const useGetPersonaCastBents = fn(() =>
    queryResult({
        data: castBents,
        status: 200 as const,
        headers: new Headers(),
    }),
);

export const useGetPersonaIdBent = fn((id: string) =>
    queryResult(
        id === 'persona-2'
            ? {
                  data: {
                      bent: Bent.Schizo,
                      tack: Bent.Empath,
                      standpoint:
                          'Wessel watches the lobby from a little way off: who thinks what of him mostly passes him by, and a guest with an odd story lifts his whole night. He has taught himself to ask the night staff how they are, and it still takes him effort.',
                      authored: true,
                      read: true,
                      leanings: { schizo: 70, empath: 45 },
                  },
                  status: 200 as const,
                  headers: new Headers(),
              }
            : id === 'persona-3'
              ? {
                    data: {
                        bent: Bent.Autist,
                        tack: Bent.Unset,
                        standpoint:
                            'Mirte is at ease when the timetable holds and she gets to go deep on signalling. A vague "we will see" wears on her, and she takes what people say at their word.',
                        authored: false,
                        read: true,
                        suggestedTack: Bent.Empath,
                        leanings: { autist: 70 },
                    },
                    status: 200 as const,
                    headers: new Headers(),
                }
              : {
                    data: undefined,
                    status: 404 as const,
                    headers: new Headers(),
                },
    ),
);

const carriesRead: Record<string, PersonaCarries> = {
    'persona-2': {
        knot: null,
        lens: 'You take a lobby in as a film: who enters, who is waiting for a cue.',
        knotAuthored: false,
        lensAuthored: false,
        read: true,
    },
    'persona-3': {
        knot: {
            sore: 'You let the 4:10 through on a signal you had not checked. Nothing happened, and you still think a careful person would have checked.',
            cover: 'You go over the rules out loud until the talk moves on.',
            want: 'You want someone to check your work and find it sound.',
        },
        lens: 'You read a room as a junction: who has right of way and who is running late.',
        knotAuthored: false,
        lensAuthored: false,
        read: true,
    },
};

export const useGetPersonaIdCarries = fn((id: string) =>
    queryResult(
        carriesRead[id]
            ? {
                  data: carriesRead[id],
                  status: 200 as const,
                  headers: new Headers(),
              }
            : {
                  data: undefined,
                  status: 404 as const,
                  headers: new Headers(),
              },
    ),
);
export const useGetPartiesPartyIdMemoryParticipantsPersonaIdStances = fn(() =>
    queryResult({ data: mockStances, status: 200, headers: new Headers() }),
);
export const usePostPartiesPartyIdMemoryParticipantsPersonaIdStances = fn(() =>
    noopMutationResult(),
);

const cduExchanges: CduExchangeSummary[] = [
    {
        turnId: 't2',
        speakerId: 'p2',
        speakerName: 'Justin de Castelnaudary Ruysch',
        kind: 'talk',
        text: 'Every place goes grey at once after dark. Nobody here lives like that.',
        status: 'queued',
        reply: null,
        asked: false,
        answered: false,
        commits: 0,
        at: 2,
        doneAt: null,
        model: 'beam-free',
    },
    {
        turnId: 't1',
        speakerId: 'p1',
        speakerName: 'Denise',
        kind: 'talk',
        text: 'A quarter of what people do here fails, most of it the same three-minute wall.',
        status: 'done',
        reply: 'I moved two Forms: a slow thought now ends as a fizzle before the wall.\n\nShall I give the slow ones more time instead?',
        asked: true,
        answered: false,
        commits: 2,
        at: 1,
        doneAt: 1,
        model: 'kimi-k2.7-code',
    },
];

export const useGetWorldsPartyIdCdu = fn(() =>
    queryResult({
        status: 200,
        data: {
            enabled: true,
            up: true,
            awake: true,
            hearing: 'Justin de Castelnaudary Ruysch',
            model: 'beam-free',
            trunk: [
                {
                    sha: '9f92336abc',
                    subject: 'fix(life): end slow turns as a fizzle',
                    author: 'Denise',
                },
                {
                    sha: '1c0ffee123',
                    subject:
                        'test(life): a slow model no longer times out the grain',
                    author: 'Denise',
                },
            ],
            pr: {
                number: 12,
                url: 'https://github.com/TimWillebrands/window-into-proompting/pull/12',
                title: 'fix(life): end slow turns as a fizzle',
                state: 'OPEN',
                checks: 'pending',
            },
            allowance: { usd: 0.2734, capUsd: 1 },
            exchanges: cduExchanges,
            models: [
                {
                    id: 'beam-free',
                    label: 'free preview',
                    tier: 'free',
                    in: 0,
                    out: 0,
                },
                {
                    id: 'deepseek-v4.1-flash',
                    label: 'quick, cheap',
                    tier: 'small',
                    in: 0.15,
                    out: 0.6,
                },
                {
                    id: 'kimi-k2.7-code',
                    label: 'the best coder, dear',
                    tier: 'capable',
                    in: 0.95,
                    out: 4,
                },
            ],
        },
    }),
);

export const useGetWorldsPartyIdCduLines = fn(() =>
    queryResult({
        status: 200,
        data: [
            {
                n: 1,
                at: 1,
                kind: 'heard',
                text: 'Justin de Castelnaudary Ruysch: Every place goes grey at once after dark.',
            },
            {
                n: 2,
                at: 2,
                kind: 'thought',
                text: 'The journal says Denise asked about the wall yesterday.',
            },
            {
                n: 3,
                at: 3,
                kind: 'tool',
                text: 'read backend/World/Places/Sleep.cs',
            },
            {
                n: 4,
                at: 4,
                kind: 'tool',
                text: 'bash dotnet test backend-test/backend-test.csproj --filter Sleep',
            },
            { n: 5, at: 5, kind: 'failed', text: 'bash failed' },
            {
                n: 6,
                at: 6,
                kind: 'say',
                text: 'Lit places stay lit while someone is in them.',
            },
        ],
    }),
);

export const mockWorlds: WorldList = {
    isAdmin: true,
    worlds: [
        {
            id: 'world-1',
            name: 'Partytown',
            stopped: false,
            current: true,
            people: 12,
            humans: 2,
        },
        {
            id: 'world-2',
            name: 'Little Harbour',
            stopped: false,
            current: false,
            people: 3,
            humans: 0,
        },
        {
            id: 'world-3',
            name: 'Old Town',
            stopped: true,
            current: false,
            people: 5,
            humans: 1,
        },
    ],
};

export const useGetWorlds = fn(() => queryResult({ data: mockWorlds }));

const freePersonas: FreePersona[] = [
    {
        id: 'persona-1',
        name: 'Indie Hacker Girl',
        bio: 'Sharp-witted millennial. Builds fast, ships often.',
    },
    {
        id: 'persona-2',
        name: 'Shaman Agile Coach',
        bio: 'Ancient being channelling agile wisdom.',
    },
];

export const useGetWorldsPartyIdPlayerFree = fn(() =>
    queryResult({ data: freePersonas }),
);
