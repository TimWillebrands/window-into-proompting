import {
    ChatLog,
    ChatMessage,
    CommandButton,
    Icon,
    PageHeader,
    ProgressBar,
    Stack,
    Text,
} from '@partytown/ui';
import { useEffect, useMemo, useRef } from 'react';
import type { RealtimeChatMessage } from '#lib/realtime-store';
import Portrait from '../../components/Portrait';
import { isShownInMessenger } from '../../lib/room-conversation';
import { Timeline } from '../../lib/time-gaps.prototype';
import { useRoomConversation } from '../../lib/use-room-conversation';
import { useOpenConversation, WORLD_ID } from '../../lib/world';
import { useChannelListing } from './works-api';
import { useWorksDesk } from './works-context';
import { channelState } from './works-lib';

const TITLE = 'Team channel';

function Plain({ children }: { children: string }) {
    return (
        <Stack
            align="center"
            justify="center"
            gap="md"
            pad="xl"
            grow
            className="text-center"
        >
            <Icon name="chat-rooms" size={48} />
            <Text as="p">{children}</Text>
        </Stack>
    );
}

export function ChannelPage() {
    const { works } = useWorksDesk();
    return works.channelId ? (
        <Channel channelId={works.channelId} />
    ) : (
        <Plain>
            There's no team channel yet. It opens once people work here.
        </Plain>
    );
}

function Channel({ channelId }: { channelId: string }) {
    const { works, playerId } = useWorksDesk();
    const openConversation = useOpenConversation();
    const { messages: all, activeIds } = useRoomConversation(
        WORLD_ID,
        channelId,
    );
    const messages = useMemo(() => all.filter(isShownInMessenger), [all]);
    const { room, checking } = useChannelListing(
        channelId,
        works.benches[0]?.personaId ?? playerId ?? undefined,
    );
    const state = channelState({
        channelId,
        said: messages.length,
        listed: !!room,
        checking,
    });

    const box = useRef<HTMLDivElement>(null);
    const atEnd = useRef(true);
    const latest = messages[messages.length - 1]?.content;
    // biome-ignore lint/correctness/useExhaustiveDependencies: follow new and streaming lines
    useEffect(() => {
        const el = box.current;
        if (el && atEnd.current) el.scrollTop = el.scrollHeight;
    }, [messages.length, latest]);

    if (state === 'loading')
        return (
            <Stack align="center" justify="center" grow>
                <ProgressBar
                    marquee
                    label="Opening the team channel"
                    className="w-[160px]"
                />
            </Stack>
        );
    if (state === 'closed')
        return (
            <Plain>
                {playerId
                    ? 'This conversation is between the people who work here.'
                    : 'This conversation is between the people who work here. Sign in if you are one of them.'}
            </Plain>
        );

    const mine = !!playerId && !!room?.members.some((m) => m.id === playerId);
    const nameOf = (m: RealtimeChatMessage) =>
        room?.members.find((x) => x.id === m.senderId)?.name ??
        works.benches.find((b) => b.personaId === m.senderId)?.name ??
        'Someone';

    return (
        <>
            <PageHeader
                icon={<Icon name="chat-rooms" size={32} />}
                title={TITLE}
                description={
                    room
                        ? room.members.map((m) => m.name).join(', ')
                        : undefined
                }
                aside={
                    <CommandButton
                        icon={<Icon name="messenger" />}
                        onClick={() =>
                            openConversation(channelId, {
                                name: room?.name || TITLE,
                                group: true,
                                spectate: !mine,
                            })
                        }
                    >
                        {mine ? 'Answer in Messenger' : 'Open in Messenger'}
                    </CommandButton>
                }
            />
            <Stack pad="md" grow>
                <ChatLog
                    ref={box}
                    aria-label={TITLE}
                    className="flex-1 px-2 py-1.5"
                    onScroll={(e) => {
                        const el = e.currentTarget;
                        atEnd.current =
                            el.scrollHeight - el.scrollTop - el.clientHeight <
                            40;
                    }}
                >
                    {messages.length === 0 && (
                        <Text as="p" tone="muted">
                            Nobody has said anything yet.
                        </Text>
                    )}
                    <Timeline
                        items={messages}
                        at={(m) => m.sendAt}
                        keyOf={(m) => m.messageId}
                        who={nameOf}
                        gist={(m) => m.content ?? ''}
                        render={(m, beat, i) => (
                            <Line
                                message={m}
                                name={nameOf(m)}
                                title={beat.title}
                                continued={
                                    !beat.broke &&
                                    messages[i - 1]?.senderId === m.senderId &&
                                    messages[i - 1]?.kind !== 'emote'
                                }
                                live={activeIds.includes(m.messageId)}
                            />
                        )}
                    />
                </ChatLog>
            </Stack>
        </>
    );
}

function Line({
    message,
    name,
    title,
    continued,
    live,
}: {
    message: RealtimeChatMessage;
    name: string;
    title?: string;
    continued: boolean;
    live: boolean;
}) {
    const failed = !message.content?.trim() && !!message.error;
    return (
        <ChatMessage
            sender={name}
            kind={message.kind === 'emote' ? 'emote' : 'say'}
            picture={<Portrait who={message.senderId} size={24} />}
            continued={continued}
            live={live && !failed}
            error={failed ? `${name} couldn't answer just then.` : undefined}
        >
            {failed ? null : <span title={title}>{message.content}</span>}
        </ChatMessage>
    );
}
