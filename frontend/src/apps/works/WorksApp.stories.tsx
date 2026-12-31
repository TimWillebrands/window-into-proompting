import type { Decorator, Meta, StoryObj } from '@storybook/react-vite';
import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { fn, type Mock } from 'storybook/test';
import {
    getGetWorldsPartyIdMessengerQueryKey,
    getGetWorldsPartyIdWorksQueryKey,
    getGetWorldsPartyIdWorksStintsIdLinesQueryKey,
    getGetWorldsPartyIdWorksTicketsNumberQueryKey,
} from '#api/party-zone';
import { useDesktopContext } from '#lib/desktop-context';
import {
    EMPTY_MESSAGES,
    type RealtimeChatMessage,
    useChatGroupMessages,
} from '#lib/realtime-store';
import type { DirectChatSummary } from '../../api/model/directChatSummary';
import type { WorksOverview } from '../../api/model/worksOverview';
import { STORY_PLAYER, seeded } from '../../components/chat/story-seed';
import StoryWindow from '../../components/desktop/StoryWindow';
import { WindowInstanceProvider } from '../../components/desktop/window-instance-context';
import { usePlayerSession, WORLD_ID } from '../../lib/world';
import WorksApp from './WorksApp';
import {
    ADA,
    ago,
    CHANNEL,
    HEDY,
    inHand,
    LINUS,
    lines,
    nobody,
    overview,
    question,
    toMerge,
    worksServer,
} from './works.mock';

const worksKey = () => getGetWorldsPartyIdWorksQueryKey(WORLD_ID);
const ticketKey = (number: number) =>
    getGetWorldsPartyIdWorksTicketsNumberQueryKey(WORLD_ID, number);
const linesKey = (stint: string) =>
    getGetWorldsPartyIdWorksStintsIdLinesQueryKey(WORLD_ID, stint);

const people = [
    { id: ADA, name: 'Ada', human: false },
    { id: LINUS, name: 'Linus', human: false },
    { id: HEDY, name: 'Hedy', human: false },
];

const room: DirectChatSummary = {
    chatGroupId: CHANNEL,
    withId: '00000000-0000-0000-0000-000000000000',
    withName: 'The Works',
    lastMessage: null,
    lastSenderId: null,
    lastAt: ago(4),
    kind: 'room',
    name: 'The Works',
    members: people,
    createdBy: ADA,
};

const say = (
    messageId: number,
    senderId: string,
    minutes: number,
    content: string,
): RealtimeChatMessage => ({
    chatGroupId: CHANNEL,
    messageId,
    content,
    reasoning: null,
    appraisal: null,
    error: null,
    senderType: 'assistant',
    senderId,
    sendAt: ago(minutes),
    metadata: null,
    generationEvents: [],
});

const talk = [
    say(
        1,
        LINUS,
        80,
        'The usual order is with the One now. Took me two tries.',
    ),
    say(2, HEDY, 78, 'Two tries is one fewer than my last one.'),
    say(3, ADA, 12, 'I have the kettle in hand. Nobody touch the teapots.'),
    say(4, ADA, 11, 'Hedy, does it also happen with three cups?'),
    say(5, HEDY, 9, 'Sometimes. Four is certain.'),
];

const works = (over: Partial<WorksOverview> = {}) =>
    seeded([
        [worksKey(), overview(over)],
        [ticketKey(14), inHand],
        [ticketKey(9), toMerge],
        [ticketKey(18), question],
        ...['stint-1', 'stint-early', 'stint-linus', 'stint-usual'].map(
            (id) => [linesKey(id), lines(id)] as const,
        ),
        [
            getGetWorldsPartyIdMessengerQueryKey(WORLD_ID, {
                personaId: LINUS,
            }),
            [room],
        ],
    ]);

const session = (userId: string | null): Decorator => {
    return (Story) => {
        usePlayerSession.setState({ userId, hydrated: true });
        return <Story />;
    };
};

const onAuto: Decorator = (Story) => {
    useQueryClient().setQueryData(['world-player', WORLD_ID, 'story-user'], {
        playerId: STORY_PLAYER,
        name: 'Grace',
        auto: true,
        isAdmin: false,
    });
    return <Story />;
};

const saying =
    (messages: RealtimeChatMessage[]): Decorator =>
    (Story) => {
        (useChatGroupMessages as unknown as Mock).mockReturnValue(messages);
        return <Story />;
    };

const intercept = (
    answer: (
        path: string,
        method: string,
        body: Record<string, string>,
    ) => Response | Promise<Response>,
) => {
    const before = globalThis.fetch;
    globalThis.fetch = async (input, init) => {
        const [, path] = String(input).split(`/${WORLD_ID}/works`);
        return path === undefined
            ? before(input, init)
            : answer(
                  path,
                  init?.method ?? 'GET',
                  init?.body ? JSON.parse(String(init.body)) : {},
              );
    };
    return () => {
        globalThis.fetch = before;
    };
};

const openWindow = fn();

const Navigable: Decorator = (Story, { args }) => {
    const [place, setPlace] = useState<Record<string, unknown>>(args);
    (useDesktopContext as unknown as Mock).mockReturnValue({
        openWindow,
        setWindowProps: (
            _: string,
            update: (p: Record<string, unknown>) => Record<string, unknown>,
        ) => setPlace(update),
    });
    return <Story args={place} />;
};

const meta = {
    title: 'Apps/WorksApp',
    component: WorksApp,
    parameters: { layout: 'fullscreen' },
    beforeEach: () => intercept(worksServer(overview())),
    decorators: [
        Navigable,
        saying(talk),
        (Story, { parameters }) => (
            <div
                className={
                    parameters.narrow
                        ? 'h-[660px] w-[470px] p-4'
                        : 'h-[632px] w-[932px] p-4'
                }
            >
                {/* biome-ignore lint/correctness/useUniqueElementIds: stories render single instance */}
                <StoryWindow id="works" title="The Works" icon="cdu">
                    <WindowInstanceProvider windowId="works">
                        <Story />
                    </WindowInstanceProvider>
                </StoryWindow>
            </div>
        ),
        works(),
    ],
} satisfies Meta<typeof WorksApp>;

export default meta;
type Story = StoryObj<typeof meta>;

const noir = { globals: { scheme: 'noir' } };

export const Tracker: Story = {};
export const TrackerNoir: Story = { ...Tracker, ...noir };
export const TrackerNarrow: Story = { parameters: { narrow: true } };

export const NoTickets: Story = {
    decorators: [works({ tickets: [], signals: [] })],
};
export const NoTicketsNoir: Story = { ...NoTickets, ...noir };
export const NobodyToPickUp: Story = { decorators: [works({ benches: [] })] };
export const NobodyToPickUpNoir: Story = { ...NobodyToPickUp, ...noir };
export const NobodyOnStaff: Story = {
    args: { page: 'benches' },
    decorators: [works(nobody)],
};
export const NobodyOnStaffNoir: Story = { ...NobodyOnStaff, ...noir };

export const TicketInHand: Story = { args: { page: 'ticket', id: '14' } };
export const TicketInHandNoir: Story = { ...TicketInHand, ...noir };
export const TicketNarrow: Story = {
    ...TicketInHand,
    parameters: { narrow: true },
};
export const TicketToMerge: Story = { args: { page: 'ticket', id: '9' } };
export const TicketToMergeNoir: Story = { ...TicketToMerge, ...noir };
export const TicketWithAQuestion: Story = {
    args: { page: 'ticket', id: '18' },
};
export const TicketWithAQuestionNoir: Story = {
    ...TicketWithAQuestion,
    ...noir,
};
export const TicketOnAuto: Story = {
    ...TicketInHand,
    decorators: [onAuto],
};
export const TicketOnAutoNoir: Story = { ...TicketOnAuto, ...noir };
export const TicketForAVisitor: Story = {
    ...TicketInHand,
    decorators: [session(null)],
};
export const TicketForAVisitorNoir: Story = { ...TicketForAVisitor, ...noir };

const benchSays = (status: number): Story => ({
    args: { page: 'benches', id: LINUS },
    decorators: [seeded([[worksKey(), overview()]])],
    beforeEach: () =>
        intercept(
            () =>
                new Response("The benches don't answer.", {
                    status,
                    headers: { 'content-type': 'text/plain' },
                }),
        ),
});

export const Benches: Story = { args: { page: 'benches' } };
export const BenchesNoir: Story = { ...Benches, ...noir };
export const BenchesNarrow: Story = {
    ...Benches,
    parameters: { narrow: true },
};
export const BenchLastTime: Story = {
    args: { page: 'benches', id: LINUS },
};
export const BenchLastTimeNoir: Story = { ...BenchLastTime, ...noir };
export const BenchUnreachable: Story = benchSays(503);
export const BenchUnreachableNoir: Story = { ...BenchUnreachable, ...noir };
export const BenchKeptNothing: Story = benchSays(404);
export const BenchKeptNothingNoir: Story = { ...BenchKeptNothing, ...noir };
export const BenchNeverUsed: Story = { args: { page: 'benches', id: HEDY } };
export const BenchNeverUsedNoir: Story = { ...BenchNeverUsed, ...noir };

export const Channel: Story = { args: { page: 'channel' } };
export const ChannelNoir: Story = { ...Channel, ...noir };
export const ChannelClosed: Story = {
    ...Channel,
    decorators: [
        saying(EMPTY_MESSAGES),
        seeded([
            [worksKey(), overview()],
            [
                getGetWorldsPartyIdMessengerQueryKey(WORLD_ID, {
                    personaId: LINUS,
                }),
                [],
            ],
        ]),
    ],
};
export const ChannelClosedNoir: Story = { ...ChannelClosed, ...noir };
export const ChannelQuiet: Story = {
    ...Channel,
    decorators: [saying(EMPTY_MESSAGES)],
};
export const ChannelQuietNoir: Story = { ...ChannelQuiet, ...noir };

const trouble = works({
    benches: overview().benches.map((b) => ({ ...b, now: null })),
    trouble:
        '403 The OpenCode Go subscription has ended. Renew it to keep using this model.',
    troubleSince: Date.now() - 15 * 86_400_000,
    allowance: { usd: 3, capUsd: 3 },
});
export const Trouble: Story = { decorators: [trouble] };
export const TroubleNoir: Story = { ...Trouble, ...noir };
export const Unreachable: Story = {
    decorators: [works({ up: false, allowance: null, model: null })],
};
export const UnreachableNoir: Story = { ...Unreachable, ...noir };

export const NotSetUp: Story = {
    decorators: [works({ ...nobody, enabled: false, up: false })],
};
export const NotSetUpNoir: Story = { ...NotSetUp, ...noir };

const never = () => new Promise<Response>(() => {});
const failing = async () =>
    new Response('{"title":"Unavailable","status":503}', {
        status: 503,
        headers: { 'content-type': 'application/json' },
    });

const answering = (answer: () => Promise<Response>) => ({
    decorators: [seeded()],
    beforeEach: () => intercept(answer),
});

export const Loading: Story = answering(never);
export const LoadingNoir: Story = { ...Loading, ...noir };
export const CannotBeRead: Story = answering(failing);
export const CannotBeReadNoir: Story = { ...CannotBeRead, ...noir };
