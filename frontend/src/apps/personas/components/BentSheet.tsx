import {
    AxisPad,
    type AxisPadPoint,
    Columns,
    ComboBox,
    CommandButton,
    Expander,
    FieldRow,
    Meter,
    PropertyList,
    Stack,
    Text,
} from '@partytown/ui';
import {
    useGetPersonaBents,
    useGetPersonaCastBents,
    useGetPersonaIdBent,
} from '#api/party-zone';
import type { Bent, BentCatalogue, CastBentSummary } from '../../../api/model';
import { WORLD_ID } from '../../../lib/world';
import {
    BENT_NAMES,
    type Build,
    buildName,
    buildOf,
    flip,
    pick,
    roll,
    settle,
} from '../bent-build';

const X_AXIS = { low: 'Others', high: 'Self' };
const Y_AXIS = { low: 'Unmoved', high: 'Moved' };
const Z_AXIS = { low: 'Roams', high: 'Locks on' };

const points = (catalogue: BentCatalogue): AxisPadPoint[] =>
    catalogue.bents.map((kind) => {
        const regard = Number(kind.regard);
        const feeling = Number(kind.feeling);
        const focus = Number(kind.focus);
        const label = BENT_NAMES[kind.bent];
        return regard === 0 && feeling === 0 && focus !== 0
            ? { id: kind.bent, label, z: focus }
            : { id: kind.bent, label, x: -regard, y: feeling };
    });

function CastBalance({
    cast,
    lands,
    personaId,
}: {
    cast: CastBentSummary;
    lands: Build | null;
    personaId?: string | null;
}) {
    const role = cast.roles.find((entry) => entry.bent === lands?.bent);
    const others = role
        ? Number(role.count) -
          Number(
              cast.members.some(
                  (member) =>
                      member.personaId === personaId &&
                      member.bent === role.bent,
              ),
          )
        : 0;
    const shared =
        others === 0
            ? 'Nobody else has this leaning.'
            : others === 1
              ? 'One other person shares this leaning.'
              : `${others} others share this leaning.`;
    const missing = cast.roles
        .filter((entry) => Number(entry.count) === 0)
        .map((entry) => BENT_NAMES[entry.bent]);
    const common = cast.roles
        .filter((entry) => entry.overrepresented)
        .map((entry) => `${BENT_NAMES[entry.bent]} (${entry.count})`);
    const coverage = ({
        negative = 0,
        neutral = 0,
        positive = 0,
    }: CastBentSummary['focus']) => `${negative} / ${neutral} / ${positive}`;
    return (
        <Stack gap="xs">
            <Text as="p">
                <Text strong>In this party: </Text>
                {role
                    ? shared
                    : 'Roll favours leanings that fewer people have.'}
                {role && lands?.tack !== 'Unset' ? ` ${role.role}` : null}
            </Text>
            <Expander
                title="Saved cast"
                count={cast.members.length}
                defaultOpen={false}
            >
                <Stack gap="sm" pad="sm">
                    <PropertyList
                        items={[
                            {
                                label: 'Missing',
                                value: missing.join(', ') || 'None',
                            },
                            common.length > 0 && {
                                label: 'Most common',
                                value: common.join(', '),
                            },
                            {
                                label: 'Self / middle / others',
                                value: coverage(cast.regard),
                            },
                            {
                                label: 'Unmoved / middle / moved',
                                value: coverage(cast.feeling),
                            },
                            {
                                label: 'Roams / middle / locks on',
                                value: coverage(cast.focus),
                            },
                        ]}
                    />
                    {cast.dynamics.map((note) => (
                        <Text as="p" key={note}>
                            {note}
                        </Text>
                    ))}
                    <PropertyList
                        items={cast.members.map((member) => ({
                            label: member.name,
                            value: buildName(member),
                        }))}
                    />
                </Stack>
            </Expander>
        </Stack>
    );
}

export default function BentSheet({
    personaId,
    name,
    bent,
    tack,
    saving,
    unsaved,
    onChange,
}: {
    personaId?: string | null;
    name: string;
    bent: Bent;
    tack: Bent;
    saving: boolean;
    unsaved: boolean;
    onChange: (build: Build) => void;
}) {
    const catalogue =
        useGetPersonaBents({
            query: { staleTime: Number.POSITIVE_INFINITY },
        }).data?.data ?? null;
    const party = useGetPersonaCastBents({ partyId: WORLD_ID });
    const cast = party.data?.status === 200 ? party.data.data : null;
    const peers =
        cast?.members.filter(
            (member) =>
                member.personaId !== personaId && member.bent !== 'Unset',
        ) ?? [];
    const kept = useGetPersonaIdBent(personaId ?? '');
    const updating = saving || unsaved || (!!personaId && kept.isPending);
    const read = !updating && kept.data?.status === 200 ? kept.data.data : null;
    const held = settle({ bent, tack });
    const set = (next: Build) => onChange(settle(next));
    const build = buildOf(catalogue, held);
    const seen =
        held.bent === 'Unset' && read && !read.authored
            ? buildOf(catalogue, read)
            : null;
    const lands = build ?? seen;
    const kind = catalogue?.bents.find((k) => k.bent === held.bent);
    const who = name.trim().split(' ')[0] || 'This one';
    const suggestion = read?.suggestedTack;

    return (
        <Stack gap="md">
            <Text as="p" tone="muted">
                What gets to them: how a moment lands, what stays with them and
                where their mind goes. They never see these labels.
            </Text>
            <Columns gap="lg" narrowBelow={520}>
                {catalogue ? (
                    <Columns.Column weight={0.9} minWidth="276px" gap="xs">
                        <AxisPad
                            label="Leaning"
                            xAxis={X_AXIS}
                            yAxis={Y_AXIS}
                            zAxis={Z_AXIS}
                            points={points(catalogue)}
                            peers={peers.map((peer) => ({
                                id: peer.personaId,
                                label: `${peer.name}: ${buildName(peer)}`,
                                x: -Number(peer.regard),
                                y: Number(peer.feeling),
                                z: Number(peer.focus),
                            }))}
                            first={held.bent === 'Unset' ? null : held.bent}
                            second={held.tack === 'Unset' ? null : held.tack}
                            firstLabel="bent"
                            secondLabel="tack"
                            marker={
                                lands
                                    ? {
                                          x: -Number(lands.regard),
                                          y: Number(lands.feeling),
                                          z: Number(lands.focus),
                                      }
                                    : null
                            }
                            onPick={(id) => set(pick(held, id as Bent))}
                        />
                        <Text as="p" tone="muted">
                            Pick a leaning, then a second they taught
                            themselves. Pick one again to drop it.
                            {peers.length > 0
                                ? ' Grey dots show the others.'
                                : null}
                        </Text>
                    </Columns.Column>
                ) : null}
                <Columns.Column gap="sm">
                    <FieldRow label="Bent" labelWidth="compact">
                        <ComboBox
                            options={[
                                { value: 'Unset', label: 'Read off the sheet' },
                                ...(Object.keys(BENT_NAMES) as Bent[])
                                    .filter((b) => b !== 'Unset')
                                    .map((b) => ({
                                        value: b,
                                        label: BENT_NAMES[b],
                                    })),
                            ]}
                            value={held.bent}
                            onChange={(event) =>
                                set({
                                    bent: event.currentTarget.value as Bent,
                                    tack: held.tack,
                                })
                            }
                        />
                    </FieldRow>
                    <FieldRow
                        label="Tack"
                        labelWidth="compact"
                        hint="A way of acting they learnt. It still takes effort."
                    >
                        <ComboBox
                            disabled={held.bent === 'Unset'}
                            options={[
                                { value: 'Unset', label: 'None' },
                                ...(Object.keys(BENT_NAMES) as Bent[])
                                    .filter(
                                        (b) => b !== 'Unset' && b !== held.bent,
                                    )
                                    .map((b) => ({
                                        value: b,
                                        label: BENT_NAMES[b],
                                    })),
                            ]}
                            value={held.tack}
                            onChange={(event) =>
                                set({
                                    bent: held.bent,
                                    tack: event.currentTarget.value as Bent,
                                })
                            }
                        />
                    </FieldRow>
                    {build ? (
                        <Stack gap="xs" aria-live="polite">
                            <Stack
                                direction="row"
                                gap="sm"
                                align="baseline"
                                wrap
                            >
                                <Text as="h3" size="title" strong>
                                    {buildName(held)}
                                </Text>
                                <Text tone="muted">{build.grade}</Text>
                            </Stack>
                            <Text as="p">{build.note}</Text>
                            <PropertyList
                                layout="stacked"
                                items={[
                                    kind && {
                                        label: 'What gets to them',
                                        value: `${who} ${kind.lean}.`,
                                    },
                                    build.learned !== null && {
                                        label: 'Taught themselves',
                                        value: `To ${build.learned}.`,
                                    },
                                    {
                                        label: 'Stamina in group chatter',
                                        value: (
                                            <Meter
                                                tone="go"
                                                value={Number(build.stamina)}
                                                label="Stamina in group chatter"
                                            />
                                        ),
                                    },
                                ]}
                            />
                        </Stack>
                    ) : (
                        <Text as="p" tone="muted">
                            {seen
                                ? `Not set. The World read ${buildName(seen)} off who they are; the pad shows where that lands.`
                                : 'Not set. The World reads it off who they are. Pick a leaning to set it yourself, or roll for one.'}
                        </Text>
                    )}
                </Columns.Column>
            </Columns>
            <Stack direction="row" gap="sm" wrap>
                <CommandButton
                    type="button"
                    disabled={!catalogue || party.isPending}
                    onClick={() =>
                        catalogue &&
                        set(
                            roll(
                                catalogue,
                                peers.map((peer) => peer.bent),
                            ),
                        )
                    }
                >
                    Roll
                </CommandButton>
                <CommandButton
                    type="button"
                    disabled={held.tack === 'Unset'}
                    onClick={() => set(flip(held))}
                >
                    Flip
                </CommandButton>
                <CommandButton
                    type="button"
                    disabled={held.bent === 'Unset'}
                    onClick={() => set({ bent: 'Unset', tack: 'Unset' })}
                >
                    Read off the sheet
                </CommandButton>
            </Stack>
            <Text as="p" tone="muted" aria-live="polite">
                {updating
                    ? unsaved && !saving
                        ? 'Updating standpoint… Save Changes to apply this draft.'
                        : 'Updating standpoint…'
                    : read?.read && read.standpoint
                      ? `${read.authored ? 'As set' : 'Read off the sheet'}: ${buildName(read)}. ${read.standpoint}`
                      : 'Standpoint unavailable.'}
            </Text>
            {read &&
            read.bent !== 'Unset' &&
            suggestion &&
            suggestion !== 'Unset' ? (
                <Stack direction="row" gap="sm" align="center" wrap>
                    <Text>Learned in play: {BENT_NAMES[suggestion]}.</Text>
                    <CommandButton
                        type="button"
                        onClick={() =>
                            set({ bent: read.bent, tack: suggestion })
                        }
                    >
                        Use {buildName({ bent: read.bent, tack: suggestion })}
                    </CommandButton>
                </Stack>
            ) : null}
            {cast ? (
                <CastBalance cast={cast} lands={lands} personaId={personaId} />
            ) : party.isError ? (
                <Text tone="muted">
                    Cast unavailable. Roll uses the usual odds.
                </Text>
            ) : null}
        </Stack>
    );
}
