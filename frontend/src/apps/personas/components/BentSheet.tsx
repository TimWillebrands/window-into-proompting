import {
    Columns,
    CommandButton,
    Expander,
    Meter,
    PropertyList,
    RadarPad,
    Stack,
    Text,
} from '@partytown/ui';
import {
    useGetPersonaBents,
    useGetPersonaCastBents,
    useGetPersonaIdBent,
} from '#api/party-zone';
import type {
    Bent,
    BentCatalogue,
    BentDegree,
    CastBentSummary,
    Leanings,
} from '../../../api/model';
import { WORLD_ID } from '../../../lib/world';
import {
    BENT_NAMES,
    type Build,
    buildName,
    flip,
    grow,
    isUnset,
    type Kind,
    type Leans,
    leansOf,
    NO_LEANS,
    roll,
    SPOKES,
    STEP,
    shapeOf,
    teach,
    usualLeans,
} from '../bent-build';

const HOW_FAR: Record<BentDegree, string> = {
    Kinda: 'Slightly. Most days it hardly shows.',
    Plain: 'Plain to see.',
    FullOn: 'Far more than most people. It shows every day.',
};

const labelOf = (
    catalogue: BentCatalogue | null,
    held: Build & { leanings?: Leanings | null },
): string => {
    const leans = leansOf(held.leanings);
    return catalogue && leans
        ? shapeOf(catalogue, leans).name
        : buildName(held);
};

function CastBalance({
    cast,
    lands,
    catalogue,
    personaId,
}: {
    cast: CastBentSummary;
    lands: Build | null;
    catalogue: BentCatalogue | null;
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
                {role && lands && lands.tack !== 'Unset'
                    ? ` ${role.role}`
                    : null}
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
                            value: labelOf(catalogue, member),
                        }))}
                    />
                </Stack>
            </Expander>
        </Stack>
    );
}

export type BentDraft = Build & { leanings: Leans | null };

export default function BentSheet({
    personaId,
    name,
    bent,
    tack,
    leanings,
    saving,
    unsaved,
    onChange,
}: {
    personaId?: string | null;
    name: string;
    bent: Bent;
    tack: Bent;
    leanings: Leans | null;
    saving: boolean;
    unsaved: boolean;
    onChange: (draft: BentDraft) => void;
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
    const who = name.trim().split(' ')[0] || 'This one';

    if (!catalogue)
        return (
            <Text as="p" tone="muted">
                {buildName({ bent, tack })}
            </Text>
        );

    const held = leanings ?? usualLeans(catalogue, { bent, tack });
    const shape = shapeOf(catalogue, held);
    const set = (next: Leans) => {
        const { bent, tack } = shapeOf(catalogue, next);
        onChange({ bent, tack, leanings: isUnset(next) ? null : next });
    };
    const seen =
        shape.bent === 'Unset' && read && !read.authored
            ? leansOf(read.leanings)
            : null;
    const lands =
        shape.bent === 'Unset' && seen ? shapeOf(catalogue, seen) : shape;
    const kind = catalogue.bents.find((k) => k.bent === shape.bent);
    const suggestion = read?.suggestedTack;
    const base =
        shape.bent === 'Unset' && read
            ? (leansOf(read.leanings) ?? usualLeans(catalogue, read))
            : held;

    return (
        <Stack gap="md">
            <Text as="p" tone="muted">
                What gets to them: how a moment lands, what stays with them and
                where their mind goes. They never see these labels.
            </Text>
            <Columns gap="lg" narrowBelow={520}>
                <Columns.Column weight={0.9} minWidth="284px" gap="xs">
                    <RadarPad
                        label="Leanings"
                        stats={SPOKES.map((id) => ({
                            id,
                            label: BENT_NAMES[id],
                            value: held[id],
                        }))}
                        max={Number(catalogue.max)}
                        step={STEP}
                        floor={Number(catalogue.tackFloor)}
                        first={shape.bent === 'Unset' ? null : shape.bent}
                        second={shape.tack === 'Unset' ? null : shape.tack}
                        firstLabel="bent"
                        secondLabel="tack"
                        outline={seen}
                        marks={peers.map((peer) => ({
                            id: peer.personaId,
                            stat: peer.bent,
                            value: Math.max(
                                0,
                                ...Object.values(
                                    leansOf(peer.leanings) ??
                                        usualLeans(catalogue, peer),
                                ),
                            ),
                            label: `${peer.name}: ${labelOf(catalogue, peer)}`,
                        }))}
                        onChange={(id, value) =>
                            set(grow(held, id as Kind, value))
                        }
                    />
                    <Text as="p" tone="muted">
                        Drag a point out to grow a leaning. The highest is their
                        bent. A runner-up past the dashed ring is a tack they
                        taught themselves.
                        {peers.length > 0
                            ? ' Grey dots show the others.'
                            : null}
                    </Text>
                </Columns.Column>
                <Columns.Column gap="sm">
                    {shape.build ? (
                        <Stack gap="xs" aria-live="polite">
                            <Stack
                                direction="row"
                                gap="sm"
                                align="baseline"
                                wrap
                            >
                                <Text as="h3" size="title" strong>
                                    {shape.name}
                                </Text>
                                <Text tone="muted">
                                    {shape.secret
                                        ? `Secret build: ${shape.degree?.prefix ?? ''}${buildName(shape)}`
                                        : shape.build.grade}
                                </Text>
                            </Stack>
                            <Text as="p">
                                {shape.secret?.note ?? shape.build.note}
                            </Text>
                            <PropertyList
                                layout="stacked"
                                items={[
                                    kind && {
                                        label: 'What gets to them',
                                        value: `${who} ${kind.lean}.`,
                                    },
                                    shape.degree && {
                                        label: 'How far',
                                        value: `${shape.strength} of ${catalogue.max}. ${HOW_FAR[shape.degree.degree]}`,
                                    },
                                    shape.build.learned !== null && {
                                        label: 'Taught themselves',
                                        value: `To ${shape.build.learned}.`,
                                    },
                                    shape.stamina !== null && {
                                        label: 'Stamina in group chatter',
                                        value: (
                                            <Meter
                                                tone="go"
                                                value={shape.stamina}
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
                                ? `Not set. The World read ${lands.name} off who they are; the outline shows that shape.`
                                : 'Not set. The World reads it off who they are. Grow a leaning to set it yourself, or roll for a shape.'}
                        </Text>
                    )}
                    <Text as="p" tone="muted">
                        {catalogue.secrets.length} rare shapes have a name of
                        their own.
                    </Text>
                </Columns.Column>
            </Columns>
            <Stack direction="row" gap="sm" wrap>
                <CommandButton
                    type="button"
                    disabled={party.isPending}
                    onClick={() =>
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
                    disabled={shape.tack === 'Unset'}
                    onClick={() => set(flip(catalogue, held))}
                >
                    Flip
                </CommandButton>
                <CommandButton
                    type="button"
                    disabled={shape.bent === 'Unset'}
                    onClick={() => set(NO_LEANS)}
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
                      ? `${read.authored ? 'As set' : 'Read off the sheet'}: ${labelOf(catalogue, read)}. ${read.standpoint}`
                      : 'Standpoint unavailable.'}
            </Text>
            {read &&
            read.bent !== 'Unset' &&
            shapeOf(catalogue, base).bent === read.bent &&
            suggestion &&
            suggestion !== 'Unset' ? (
                <Stack direction="row" gap="sm" align="center" wrap>
                    <Text>Grew in play: {BENT_NAMES[suggestion]}.</Text>
                    <CommandButton
                        type="button"
                        onClick={() =>
                            set(teach(catalogue, base, suggestion as Kind))
                        }
                    >
                        Grow {BENT_NAMES[suggestion]} into a tack
                    </CommandButton>
                </Stack>
            ) : null}
            {cast ? (
                <CastBalance
                    cast={cast}
                    lands={lands.bent === 'Unset' ? null : lands}
                    catalogue={catalogue}
                    personaId={personaId}
                />
            ) : party.isError ? (
                <Text tone="muted">
                    Cast unavailable. Roll uses the usual odds.
                </Text>
            ) : null}
        </Stack>
    );
}
