import {
    CommandButton,
    Icon,
    ProgressBar,
    Stack,
    StatusBar,
    StatusBarField,
    StatusText,
    Text,
    Toolbar,
    ToolbarButton,
    ToolbarSeparator,
    WindowLayout,
} from '@partytown/ui';
import { type ReactNode, useCallback, useMemo, useState } from 'react';
import { useDesktopContext } from '#lib/desktop-context';
import { useWindowInstance } from '../../components/desktop/window-instance-context';
import { useIsAdmin, usePlayerId, usePlayerOnAuto } from '../../lib/world';
import { useNow } from '../board/board-lib';
import { BenchesPage, BenchesTasks } from './BenchesPage';
import { ChannelPage } from './ChannelPage';
import FileTicketDialog from './FileTicketDialog';
import { TicketPage, TicketTasks } from './TicketPage';
import { TrackerPage, TrackerTasks } from './TrackerPage';
import { useWorks } from './works-api';
import { WorksProvider } from './works-context';
import {
    allowanceLine,
    FOLDED_AT_FIRST,
    isOpen,
    noticesOf,
    placeFrom,
    type WorksPlace,
} from './works-lib';

const LABELS: Record<WorksPlace['page'], string> = {
    tracker: 'Tracker',
    ticket: 'Ticket',
    benches: 'Benches',
    channel: 'Team channel',
};

function Notice({ children }: { children: ReactNode }) {
    return (
        <WindowLayout>
            <Stack
                align="center"
                justify="center"
                gap="md"
                pad="xl"
                className="h-full text-center"
            >
                {children}
            </Stack>
        </WindowLayout>
    );
}

export default function WorksApp({ page, id }: { page?: string; id?: string }) {
    const { windowId } = useWindowInstance();
    const { setWindowProps } = useDesktopContext();
    const { works, error, retry } = useWorks();
    const now = useNow();
    const playerId = usePlayerId();
    const onAuto = usePlayerOnAuto();
    const isAdmin = useIsAdmin();
    const [who, setWho] = useState<string | null>(null);
    const [folded, setFolded] = useState(FOLDED_AT_FIRST);
    const [filing, setFiling] = useState(false);

    const go = useCallback(
        (place: WorksPlace) =>
            setWindowProps(windowId, (p) => ({
                ...p,
                page: place.page,
                id: 'id' in place ? place.id : undefined,
            })),
        [setWindowProps, windowId],
    );
    const desk = useMemo(
        () => (works ? { works, now, playerId, onAuto, isAdmin, go } : null),
        [works, now, playerId, onAuto, isAdmin, go],
    );

    if (!desk)
        return (
            <Notice>
                {error ? (
                    <>
                        <StatusText tone="danger">
                            The Works can't be read right now.
                        </StatusText>
                        <CommandButton onClick={retry}>Try again</CommandButton>
                    </>
                ) : (
                    <ProgressBar
                        marquee
                        label="Opening The Works"
                        className="w-[160px]"
                    />
                )}
            </Notice>
        );
    if (!desk.works.enabled)
        return (
            <Notice>
                <Icon name="cdu" size={48} />
                <Text as="h3" size="title">
                    The Works isn't open in this World
                </Text>
                <Text as="p" tone="muted">
                    Here people would work on the code this World runs on.
                    Nobody has set that up for this World.
                </Text>
            </Notice>
        );

    const here = placeFrom(page, id);
    const { benches, tickets, allowance } = desk.works;
    const atBench = benches.filter((b) => b.now).length;
    const openTickets = tickets.filter(isOpen).length;

    const notices = noticesOf(desk.works, now).filter(
        (n) => n.id !== 'nobody' || here.page !== 'benches',
    );

    const toolbar = (
        <Toolbar key="tools" aria-label="The Works">
            <ToolbarButton
                icon={<Icon name="clipboard" />}
                pressed={here.page === 'tracker'}
                onClick={() => go({ page: 'tracker' })}
            >
                Tracker
            </ToolbarButton>
            <ToolbarButton
                icon={<Icon name="tools" />}
                pressed={here.page === 'benches'}
                onClick={() => go({ page: 'benches' })}
            >
                Benches{atBench > 0 ? ` (${atBench})` : ''}
            </ToolbarButton>
            <ToolbarButton
                icon={<Icon name="chat-rooms" />}
                pressed={here.page === 'channel'}
                onClick={() => go({ page: 'channel' })}
            >
                Team channel
            </ToolbarButton>
            <ToolbarSeparator />
            <ToolbarButton
                icon={<Icon name="add" />}
                disabled={!playerId}
                title={playerId ? undefined : 'Sign in to file a ticket'}
                onClick={() => setFiling(true)}
            >
                File a ticket
            </ToolbarButton>
        </Toolbar>
    );

    const tasks =
        here.page === 'tracker' ? (
            <TrackerTasks who={who} onWho={setWho} />
        ) : here.page === 'ticket' ? (
            <TicketTasks key={here.id} number={here.id} />
        ) : here.page === 'benches' ? (
            <BenchesTasks id={here.id} />
        ) : undefined;

    return (
        <WorksProvider value={desk}>
            <WindowLayout
                scroll="none"
                contentLabel={LABELS[here.page]}
                taskPaneLabel="The Works"
                taskPane={tasks}
                narrowBelow={640}
                toolbar={[
                    toolbar,
                    ...notices.map((n) => (
                        <StatusText
                            key={n.id}
                            variant="bar"
                            tone={n.tone}
                            role={n.id === 'trouble' ? 'alert' : undefined}
                        >
                            {n.text}
                        </StatusText>
                    )),
                ]}
                statusBar={
                    <StatusBar>
                        <StatusBarField grow>
                            {openTickets === 1
                                ? '1 open ticket'
                                : `${openTickets} open tickets`}
                        </StatusBarField>
                        <StatusBarField>
                            {atBench === 0
                                ? 'Nobody at the bench'
                                : `${atBench} at the bench`}
                        </StatusBarField>
                        {allowance && (
                            <StatusBarField icon={<Icon name="money" />}>
                                {allowanceLine(allowance)}
                            </StatusBarField>
                        )}
                    </StatusBar>
                }
            >
                {here.page === 'ticket' ? (
                    <TicketPage key={here.id} number={here.id} />
                ) : here.page === 'benches' ? (
                    <BenchesPage id={here.id} />
                ) : here.page === 'channel' ? (
                    <ChannelPage />
                ) : (
                    <TrackerPage
                        who={who}
                        onClearWho={() => setWho(null)}
                        folded={folded}
                        onFold={(group, collapsed) =>
                            setFolded((was) => ({ ...was, [group]: collapsed }))
                        }
                        onFile={() => setFiling(true)}
                    />
                )}
            </WindowLayout>
            {filing && (
                <FileTicketDialog
                    onClose={() => setFiling(false)}
                    onFiled={(number) => {
                        setFiling(false);
                        go({ page: 'ticket', id: number });
                    }}
                />
            )}
        </WorksProvider>
    );
}
