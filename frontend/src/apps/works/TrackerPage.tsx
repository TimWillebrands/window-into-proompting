import {
    CommandButton,
    Hyperlink,
    Icon,
    type IconName,
    ListView,
    Stack,
    TaskPane,
    TaskPaneLink,
    TaskPaneSection,
    Text,
} from '@partytown/ui';
import type { TicketSummary } from '../../api/model/ticketSummary';
import { fullDate, relativeTime } from '../board/board-lib';
import { useWorksDesk } from './works-context';
import {
    groupOfTicket,
    heldBy,
    holderFilters,
    holderOf,
    isOpen,
    KIND_WORDS,
    latestSignals,
    newestFirst,
    prLine,
    ticketGroups,
} from './works-lib';

export const KIND_ICONS: Record<string, IconName> = {
    bug: 'warning',
    feature: 'sparkle',
    chore: 'tools',
};

export const PR_ICONS: Record<string, IconName> = {
    go: 'check',
    neutral: 'info',
    caution: 'hourglass',
    danger: 'error',
};

const COLUMNS = [
    { key: 'title', header: 'Ticket', width: 'minmax(180px, 1fr)', wrap: true },
    { key: 'holder', header: 'Who has it', width: 'minmax(80px, 130px)' },
    { key: 'pr', header: 'Pull request', width: 'max-content' },
    { key: 'updated', header: 'Changed', width: 'max-content' },
];

function Holder({ ticket }: { ticket: TicketSummary }) {
    const has = holderOf(ticket);
    if (!has) return <Text tone="muted">nobody</Text>;
    return (
        <Stack.Item truncate title={has.name}>
            {has.name}
            {has.reviews ? ' (reviews)' : ''}
        </Stack.Item>
    );
}

function PullRequest({ ticket }: { ticket: TicketSummary }) {
    if (ticket.asksTheOne)
        return (
            <Stack as="span" direction="row" align="center" gap="xs">
                <Icon name="help" />
                asks a question
            </Stack>
        );
    const pr = prLine(ticket);
    if (!pr) return null;
    return (
        <Stack as="span" direction="row" align="center" gap="xs">
            <Icon name={PR_ICONS[pr.tone]} />#{ticket.pr} {pr.short}
        </Stack>
    );
}

export function TrackerPage({
    who,
    onClearWho,
    folded,
    onFold,
    onFile,
}: {
    who: string | null;
    onClearWho: () => void;
    folded: Readonly<Record<string, boolean>>;
    onFold: (group: string, collapsed: boolean) => void;
    onFile: () => void;
}) {
    const { works, now, playerId, go } = useWorksDesk();
    if (works.tickets.length === 0)
        return (
            <Stack
                align="center"
                justify="center"
                gap="md"
                pad="xl"
                className="h-full text-center"
            >
                <Icon name="clipboard" size={48} />
                <Text as="h3" size="title">
                    No tickets yet
                </Text>
                <Text as="p" tone="muted">
                    A ticket is something here that's broken or missing. The
                    people of {works.name ?? 'The Works'} pick them up.
                </Text>
                {playerId && (
                    <CommandButton isDefault type="button" onClick={onFile}>
                        File the first one
                    </CommandButton>
                )}
            </Stack>
        );
    const shown = newestFirst(heldBy(works.tickets, who));
    return (
        <Stack pad="md" className="h-full">
            <ListView
                className="min-h-0 flex-1"
                label="Tickets"
                activateOn="single"
                selectionMode="none"
                onActivate={(id) => go({ page: 'ticket', id })}
                columns={COLUMNS}
                groups={ticketGroups(folded)}
                onGroupToggle={onFold}
                empty={
                    <>
                        No tickets here.{' '}
                        <Hyperlink onClick={onClearWho}>
                            Show everyone's
                        </Hyperlink>
                    </>
                }
                items={shown.map((t) => ({
                    id: String(t.number),
                    group: groupOfTicket(t, now),
                    icon: (
                        <Icon
                            name={KIND_ICONS[t.kind] ?? 'document'}
                            label={KIND_WORDS[t.kind] ?? t.kind}
                        />
                    ),
                    label: (
                        <span title={t.title}>
                            #{t.number} {t.title}
                        </span>
                    ),
                    cells: {
                        holder: <Holder ticket={t} />,
                        pr: <PullRequest ticket={t} />,
                        updated: (
                            <span title={fullDate(Number(t.updatedAt))}>
                                {relativeTime(Number(t.updatedAt), now)}
                            </span>
                        ),
                    },
                }))}
            />
        </Stack>
    );
}

export function TrackerTasks({
    who,
    onWho,
}: {
    who: string | null;
    onWho: (who: string | null) => void;
}) {
    const { works, now } = useWorksDesk();
    const open = works.tickets.filter(isOpen).length;
    const signals = latestSignals(works.signals);
    return (
        <TaskPane>
            <TaskPaneSection
                title="Who has it"
                icon={<Icon name="users" size={32} />}
            >
                <TaskPaneLink
                    icon={<Icon name="users" />}
                    aria-current={who === null ? 'true' : undefined}
                    onClick={() => onWho(null)}
                >
                    Everyone ({open})
                </TaskPaneLink>
                {holderFilters(works.tickets, works.benches).map((f) => (
                    <TaskPaneLink
                        key={f.id}
                        icon={<Icon name="user" />}
                        aria-current={who === f.id ? 'true' : undefined}
                        onClick={() => onWho(f.id)}
                    >
                        {f.name} ({f.open})
                    </TaskPaneLink>
                ))}
            </TaskPaneSection>
            <TaskPaneSection title="Ran into lately">
                {signals.length === 0 ? (
                    <p>Nobody ran into anything the last two days.</p>
                ) : (
                    <Stack as="ul" gap="md">
                        {signals.map((s) => (
                            <li
                                key={`${s.kind}-${s.who}-${s.what}`}
                                className="wrap-anywhere"
                                title={fullDate(Number(s.at))}
                            >
                                <Text as="strong" strong>
                                    {s.kind === 'failure'
                                        ? `${s.who}, ${s.times} times`
                                        : `${s.who} found no way to`}
                                </Text>
                                <span className="block">{s.what}</span>
                                <Text tone="muted">
                                    {relativeTime(Number(s.at), now)}
                                </Text>
                            </li>
                        ))}
                    </Stack>
                )}
            </TaskPaneSection>
        </TaskPane>
    );
}
