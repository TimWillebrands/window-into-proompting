import {
    CheckBox,
    ComboBox,
    CommandButton,
    FieldRow,
    GroupBox,
    Hyperlink,
    Icon,
    PageHeader,
    Pane,
    Post,
    PropertyList,
    Stack,
    StatusText,
    TaskPane,
    TaskPaneLink,
    TaskPaneSection,
    Text,
    TextArea,
} from '@partytown/ui';
import { type ReactNode, useState } from 'react';
import type { StintSummary } from '../../api/model/stintSummary';
import type { TicketEntrySummary } from '../../api/model/ticketEntrySummary';
import type { TicketSummary } from '../../api/model/ticketSummary';
import Portrait from '../../components/Portrait';
import { WORLD_ID } from '../../lib/world';
import { fullDate, relativeTime } from '../board/board-lib';
import { refusal } from '../messenger/conversations';
import StopStint from './StopStint';
import { KIND_ICONS, PR_ICONS } from './TrackerPage';
import Transcript from './Transcript';
import { useCommentOnTicket, useMoveTicket, useTicket } from './works-api';
import { ON_AUTO, useWorksDesk } from './works-context';
import {
    entryText,
    holderOf,
    isOpen,
    isRunning,
    KIND_WORDS,
    type Moment,
    type Move,
    money,
    movesFor,
    prLine,
    standsAt,
    stintLine,
    stintOnTicket,
    takersFor,
    timeline,
} from './works-lib';

function When({ at }: { at: number | string }) {
    const { now } = useWorksDesk();
    return (
        <span title={fullDate(Number(at))}>
            {relativeTime(Number(at), now)}
        </span>
    );
}

function Said({ entry, did }: { entry: TicketEntrySummary; did: string }) {
    return (
        <Post
            size="compact"
            picture={<Portrait who={entry.byId ?? entry.by} size={32} />}
            title={`${entry.by} ${did}`}
            meta={<When at={entry.at} />}
        >
            <Text as="p" size="reading">
                {entry.text}
            </Text>
        </Post>
    );
}

function Happened({ entry }: { entry: TicketEntrySummary }) {
    return (
        <Stack direction="row" align="start" gap="sm" className="px-2">
            <Icon name={entry.kind === 'pr' ? 'link' : 'forward'} />
            <Stack.Item grow className="wrap-anywhere whitespace-pre-line">
                <Text strong>
                    {entry.by}
                    {entry.kind === 'moved' ? '' : ':'}
                </Text>{' '}
                {entryText(entry)}
            </Stack.Item>
            <Text tone="muted">
                <When at={entry.at} />
            </Text>
        </Stack>
    );
}

function Sat({ stint }: { stint: StintSummary }) {
    const { now, isAdmin } = useWorksDesk();
    const running = isRunning(stint);
    const [open, setOpen] = useState(running);
    const left =
        stint.outcome === 'handed-in' || stint.outcome === 'reviewed'
            ? null
            : stint.said;
    return (
        <Post
            size="compact"
            current={running}
            picture={<Portrait who={stint.personaId} size={32} />}
            title={stintOnTicket(stint)}
            meta={<When at={stint.endedAt ?? stint.startedAt} />}
            actions={
                <Stack direction="row" gap="md" align="center">
                    <Hyperlink
                        aria-expanded={open}
                        onClick={() => setOpen(!open)}
                    >
                        {open ? 'Hide what they did' : 'Show what they did'}
                    </Hyperlink>
                    {running && isAdmin && <StopStint stint={stint} />}
                </Stack>
            }
        >
            <Stack gap="xs">
                <Text as="p" className="first-letter:uppercase">
                    {stintLine(stint, now)}
                </Text>
                {stint.error && (
                    <StatusText tone="danger">{stint.error}</StatusText>
                )}
                {!running && left && (
                    <Text as="p" size="reading">
                        {left}
                    </Text>
                )}
                {open && <Transcript stint={stint} className="max-h-[260px]" />}
            </Stack>
        </Post>
    );
}

const moment = (m: Moment): ReactNode =>
    m.type === 'stint' ? (
        <Sat key={m.key} stint={m.stint} />
    ) : m.type === 'said' ? (
        <Said key={m.key} entry={m.entry} did={m.did} />
    ) : (
        <Happened key={m.key} entry={m.entry} />
    );

function QuestionBar({ ticket }: { ticket: TicketSummary }) {
    const { works, playerId } = useWorksDesk();
    if (!ticket.asksTheOne) return null;
    const worksHere = works.benches.some((b) => b.personaId === playerId);
    return (
        <StatusText variant="bar" tone="caution" icon={<Icon name="help" />}>
            {ticket.assignee ?? 'Whoever had it'} put this down with a question
            for the One.{' '}
            {worksHere
                ? "It waits for a comment from someone who doesn't work here."
                : 'Answer it in a comment below, and the work can go on.'}
        </StatusText>
    );
}

function HeldUpBar({ ticket }: { ticket: TicketSummary }) {
    const { go } = useWorksDesk();
    if (ticket.waitsFor === null) return null;
    const first = String(ticket.waitsFor);
    return (
        <StatusText
            variant="bar"
            tone="neutral"
            actions={
                <Hyperlink onClick={() => go({ page: 'ticket', id: first })}>
                    Go to #{first}
                </Hyperlink>
            }
        >
            This can only be built once #{first} has landed. Nobody picks it up
            before that.
        </StatusText>
    );
}

function PullRequestBar({ ticket }: { ticket: TicketSummary }) {
    const pr = prLine(ticket);
    return pr ? (
        <StatusText
            variant="bar"
            tone={pr.tone}
            icon={<Icon name={PR_ICONS[pr.tone]} />}
            actions={
                ticket.prUrl ? (
                    <Hyperlink
                        href={ticket.prUrl}
                        target="_blank"
                        rel="noreferrer"
                    >
                        Open it on GitHub
                    </Hyperlink>
                ) : undefined
            }
        >
            {pr.text}
        </StatusText>
    ) : null;
}

function CommentForm({ ticket }: { ticket: TicketSummary }) {
    const { playerId, onAuto, isAdmin } = useWorksDesk();
    const comment = useCommentOnTicket();
    const [text, setText] = useState('');
    const [choice, setChoice] = useState<boolean | null>(null);
    const asMyself = !!playerId && !onAuto;
    const asTheOne = isAdmin && (!asMyself || (choice ?? ticket.asksTheOne));
    if (!asMyself && !isAdmin && onAuto)
        return <StatusText tone="caution">{ON_AUTO}</StatusText>;
    if (!asMyself && !isAdmin)
        return (
            <Text as="p" tone="muted">
                Sign in to comment on this ticket.
            </Text>
        );
    const said = text.trim();
    const submit = () => {
        if (!said || comment.isPending) return;
        comment.mutate(
            {
                partyId: WORLD_ID,
                number: Number(ticket.number),
                data: { text: said, asTheOne },
            },
            {
                onSuccess: () => {
                    setText('');
                    setChoice(null);
                },
            },
        );
    };
    return (
        <Stack
            as="form"
            gap="sm"
            onSubmit={(e) => {
                e.preventDefault();
                submit();
            }}
        >
            <TextArea
                rows={3}
                maxLength={4000}
                value={text}
                aria-label="Your comment"
                placeholder={
                    ticket.asksTheOne
                        ? 'Answer the question'
                        : 'Say something about this ticket'
                }
                onChange={(e) => setText(e.currentTarget.value)}
                onKeyDown={(e) => {
                    if (e.key !== 'Enter' || !(e.ctrlKey || e.metaKey)) return;
                    e.preventDefault();
                    submit();
                }}
            />
            {comment.error && (
                <StatusText tone="danger">
                    {refusal(comment.error, "Your comment didn't arrive.")}
                </StatusText>
            )}
            <Stack direction="row" justify="end" align="center" gap="md" wrap>
                {isAdmin && (
                    <CheckBox
                        checked={asTheOne}
                        disabled={!asMyself}
                        onChange={(e) => setChoice(e.currentTarget.checked)}
                    >
                        Say it as the One, not as yourself
                    </CheckBox>
                )}
                <CommandButton
                    type="submit"
                    isDefault
                    disabled={!said || comment.isPending}
                >
                    Comment
                </CommandButton>
            </Stack>
        </Stack>
    );
}

export function TicketPage({ number }: { number: string }) {
    const { works, go } = useWorksDesk();
    const { detail, error, retry } = useTicket(number);
    const ticket =
        detail?.ticket ??
        works.tickets.find((t) => String(t.number) === number);

    if (!ticket)
        return (
            <Stack align="center" justify="center" gap="md" pad="xl" grow>
                <Text as="p">
                    {error
                        ? Number(error.status) === 404
                            ? `There's no ticket #${number}.`
                            : "This ticket can't be read right now."
                        : 'Fetching the ticket…'}
                </Text>
                {error && (
                    <Stack direction="row" gap="sm">
                        <CommandButton onClick={retry}>Try again</CommandButton>
                        <CommandButton onClick={() => go({ page: 'tracker' })}>
                            Back to the tracker
                        </CommandButton>
                    </Stack>
                )}
            </Stack>
        );

    const holder = isOpen(ticket) ? holderOf(ticket) : null;
    return (
        <>
            <PageHeader
                icon={
                    <Icon
                        name={KIND_ICONS[ticket.kind] ?? 'document'}
                        size={32}
                    />
                }
                title={`Ticket #${ticket.number}`}
                description={[
                    KIND_WORDS[ticket.kind] ?? ticket.kind,
                    standsAt(ticket),
                    holder &&
                        `${holder.name} ${holder.reviews ? 'reviews' : 'has'} it`,
                ]
                    .filter(Boolean)
                    .join(' · ')}
            />
            <QuestionBar ticket={ticket} />
            <HeldUpBar ticket={ticket} />
            <PullRequestBar ticket={ticket} />
            <Pane pad="lg" tabIndex={0} aria-label={`Ticket #${number}`}>
                {detail ? (
                    <Stack gap="lg">
                        <Text as="h3" size="title" className="wrap-anywhere">
                            {ticket.title}
                        </Text>
                        <GroupBox title="What it's about">
                            <Text as="p" size="reading">
                                {detail.body || 'Nothing more was written.'}
                            </Text>
                            {detail.doneWhen && (
                                <Stack gap="xxs">
                                    <Text as="h4" strong>
                                        Done when
                                    </Text>
                                    <Text as="p" size="reading">
                                        {detail.doneWhen}
                                    </Text>
                                </Stack>
                            )}
                        </GroupBox>
                        <GroupBox title="What happened">
                            {detail.entries.length + detail.stints.length ===
                                0 && (
                                <Text as="p" tone="muted">
                                    Nothing yet.
                                </Text>
                            )}
                            {timeline(detail.entries, detail.stints).map(
                                moment,
                            )}
                            <CommentForm ticket={ticket} />
                        </GroupBox>
                    </Stack>
                ) : error ? (
                    <Stack direction="row" gap="md" align="center">
                        <StatusText tone="danger">
                            The rest of this ticket can't be read right now.
                        </StatusText>
                        <CommandButton onClick={retry}>Try again</CommandButton>
                    </Stack>
                ) : (
                    <Text as="p" tone="muted">
                        Fetching the ticket…
                    </Text>
                )}
            </Pane>
        </>
    );
}

function MoveForm({ ticket }: { ticket: TicketSummary }) {
    const { works } = useWorksDesk();
    const move = useMoveTicket();
    const moves = movesFor(ticket);
    const takers = takersFor(ticket, works.benches);
    const [status, setStatus] = useState<Move['status'] | ''>('');
    const [who, setWho] = useState('');
    const chosen = moves.find((m) => m.status === status);
    const taker = takers.find((b) => b.personaId === who);
    const ready = !!chosen && (!chosen.needsSomeone || !!taker);
    return (
        <Stack
            as="form"
            gap="sm"
            onSubmit={(e) => {
                e.preventDefault();
                if (!ready || move.isPending) return;
                move.mutate(
                    {
                        partyId: WORLD_ID,
                        number: Number(ticket.number),
                        data: {
                            status: chosen.status,
                            assigneeId:
                                (chosen.needsSomeone && taker?.personaId) ||
                                null,
                        },
                    },
                    {
                        onSuccess: () => {
                            setStatus('');
                            setWho('');
                        },
                    },
                );
            }}
        >
            <ComboBox
                aria-label="Move this ticket to"
                value={chosen?.status ?? ''}
                onChange={(e) =>
                    setStatus(e.currentTarget.value as Move['status'])
                }
            >
                <option value="">Move it to…</option>
                {moves.map((m) => (
                    <option
                        key={m.status}
                        value={m.status}
                        disabled={m.needsSomeone && takers.length === 0}
                    >
                        {m.label}
                    </option>
                ))}
            </ComboBox>
            {chosen?.needsSomeone && (
                <FieldRow label="Who takes it" layout="stacked">
                    <ComboBox
                        value={taker ? who : ''}
                        onChange={(e) => setWho(e.currentTarget.value)}
                    >
                        <option value="">Pick someone…</option>
                        {takers.map((b) => (
                            <option key={b.personaId} value={b.personaId}>
                                {b.name}
                            </option>
                        ))}
                    </ComboBox>
                </FieldRow>
            )}
            <Stack direction="row">
                <CommandButton
                    type="submit"
                    size="small"
                    disabled={!ready || move.isPending}
                >
                    Move
                </CommandButton>
            </Stack>
            {move.error && (
                <StatusText tone="danger">
                    {refusal(move.error, "It couldn't be moved.")}
                </StatusText>
            )}
        </Stack>
    );
}

export function TicketTasks({ number }: { number: string }) {
    const { works, isAdmin, go } = useWorksDesk();
    const { detail } = useTicket(number);
    const ticket =
        detail?.ticket ??
        works.tickets.find((t) => String(t.number) === number);
    if (!ticket) return null;
    return (
        <TaskPane>
            <TaskPaneSection
                title="Details"
                icon={<Icon name="clipboard" size={32} />}
            >
                <TaskPaneLink
                    icon={<Icon name="back" />}
                    onClick={() => go({ page: 'tracker' })}
                >
                    Back to the tracker
                </TaskPaneLink>
                <PropertyList
                    layout="stacked"
                    items={[
                        {
                            label: 'Stands at',
                            value: standsAt(ticket),
                        },
                        {
                            label: 'Kind',
                            value: KIND_WORDS[ticket.kind] ?? ticket.kind,
                        },
                        {
                            label: 'Who has it',
                            value: ticket.assignee ?? 'nobody',
                        },
                        !!ticket.reviewer && {
                            label: 'Reviewed by',
                            value: ticket.reviewer,
                        },
                        { label: 'Reported by', value: ticket.reporter },
                        {
                            label: 'Reported',
                            value: <When at={ticket.at} />,
                        },
                        ticket.issue !== null && {
                            label: 'Comes from',
                            value: `GitHub issue #${ticket.issue}`,
                        },
                        !!detail?.branch && {
                            label: 'Branch',
                            value: detail.branch,
                        },
                        Number(ticket.usd) > 0 && {
                            label: 'Cost so far',
                            value: money(ticket.usd),
                        },
                    ]}
                />
            </TaskPaneSection>
            {isAdmin && (
                <TaskPaneSection title="Move it">
                    <MoveForm key={ticket.status} ticket={ticket} />
                </TaskPaneSection>
            )}
        </TaskPane>
    );
}
