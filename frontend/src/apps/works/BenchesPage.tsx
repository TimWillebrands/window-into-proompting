import {
    CommandButton,
    Hyperlink,
    Icon,
    PageHeader,
    ProgressBar,
    Stack,
    TaskPane,
    TaskPaneLink,
    TaskPaneSection,
    Text,
} from '@partytown/ui';
import { useDesktopContext } from '#lib/desktop-context';
import type { BenchSummary } from '../../api/model/benchSummary';
import Portrait from '../../components/Portrait';
import StopStint from './StopStint';
import Transcript from './Transcript';
import { useWorksDesk } from './works-context';
import {
    allowanceLine,
    allowanceTone,
    benchLine,
    byPresence,
    stintDoing,
    stintLine,
} from './works-lib';

const benchOf = (benches: readonly BenchSummary[], id?: string) =>
    benches.find((b) => b.personaId === id) ?? byPresence(benches)[0];

export function BenchesPage({ id }: { id?: string }) {
    const { works, now, isAdmin, go } = useWorksDesk();
    const { openWindow } = useDesktopContext();
    const bench = benchOf(works.benches, id);
    if (!bench)
        return (
            <Stack
                align="center"
                justify="center"
                gap="md"
                pad="xl"
                grow
                className="text-center"
            >
                <Icon name="cdu" size={48} />
                <Text as="h3" size="title">
                    Nobody works here yet
                </Text>
                <Text as="p" tone="muted">
                    Someone who's hired gets a bench, picks up tickets and works
                    on the code of this World.
                </Text>
                {isAdmin && works.companyId && (
                    <CommandButton
                        onClick={() =>
                            openWindow('jobs', {
                                props: { page: 'company', id: works.companyId },
                            })
                        }
                    >
                        Hire someone in Work & Wants
                    </CommandButton>
                )}
            </Stack>
        );
    const stint = bench.now ?? bench.last;
    return (
        <>
            <PageHeader
                icon={<Portrait who={bench.personaId} size={48} />}
                title={bench.name}
                description={`${bench.title} · ${benchLine(bench)}`}
            />
            {stint ? (
                <Stack gap="sm" pad="md" grow>
                    <Stack direction="row" align="center" gap="md">
                        <Stack.Item grow>
                            {bench.now ? 'Now' : 'Last time'}:{' '}
                            {stintDoing(stint)} · {stintLine(stint, now)}
                            {stint.ticket !== null && (
                                <>
                                    {' · '}
                                    <Hyperlink
                                        onClick={() =>
                                            go({
                                                page: 'ticket',
                                                id: String(stint.ticket),
                                            })
                                        }
                                    >
                                        Open ticket #{stint.ticket}
                                    </Hyperlink>
                                </>
                            )}
                        </Stack.Item>
                        {isAdmin && bench.now && (
                            <StopStint key={bench.now.id} stint={bench.now} />
                        )}
                    </Stack>
                    <Transcript
                        key={stint.id}
                        stint={stint}
                        className="min-h-[120px] flex-1"
                    />
                </Stack>
            ) : (
                <Stack align="center" justify="center" pad="xl" grow>
                    <Text as="p" tone="muted">
                        {bench.name} hasn't sat down at the bench yet.
                    </Text>
                </Stack>
            )}
        </>
    );
}

export function BenchesTasks({ id }: { id?: string }) {
    const { works, go } = useWorksDesk();
    const current = benchOf(works.benches, id)?.personaId;
    return (
        <TaskPane>
            <TaskPaneSection
                title="Who works here"
                icon={<Icon name="users" size={32} />}
            >
                {works.benches.length === 0 ? (
                    <p>Nobody yet.</p>
                ) : (
                    byPresence(works.benches).map((b) => (
                        <TaskPaneLink
                            key={b.personaId}
                            icon={
                                <Portrait
                                    who={b.personaId}
                                    size={24}
                                    presence={
                                        b.now
                                            ? 'online'
                                            : b.onShift
                                              ? 'away'
                                              : 'offline'
                                    }
                                />
                            }
                            aria-current={
                                b.personaId === current ? 'true' : undefined
                            }
                            onClick={() =>
                                go({ page: 'benches', id: b.personaId })
                            }
                        >
                            {b.name}
                            <span className="block">{benchLine(b)}</span>
                        </TaskPaneLink>
                    ))
                )}
            </TaskPaneSection>
            <TaskPaneSection title="Today">
                {works.allowance ? (
                    <Stack gap="xs">
                        <ProgressBar
                            label="Allowance spent today"
                            value={Number(works.allowance.usd)}
                            max={Number(works.allowance.capUsd)}
                            tone={allowanceTone(works.allowance)}
                        />
                        <p>{allowanceLine(works.allowance)}</p>
                    </Stack>
                ) : (
                    <p>What was spent today isn't known right now.</p>
                )}
                {works.model && <p>They work with {works.model}.</p>}
            </TaskPaneSection>
        </TaskPane>
    );
}
