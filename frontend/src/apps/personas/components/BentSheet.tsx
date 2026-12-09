import {
    AxisPad,
    type AxisPadPoint,
    Columns,
    ComboBox,
    CommandButton,
    FieldRow,
    Meter,
    PropertyList,
    Stack,
    StatusText,
    Text,
} from '@partytown/ui';
import { useGetPersonaBents, useGetPersonaIdBent } from '#api/party-zone';
import type { Bent, BentCatalogue } from '../../../api/model';
import {
    BENT_NAMES,
    type Build,
    buildName,
    buildOf,
    flip,
    gradeLabel,
    gradeTone,
    pick,
    roll,
    settle,
} from '../bent-build';

const X_AXIS = { low: 'Moral', high: 'Immoral' };
const Y_AXIS = { low: 'Unemotional', high: 'Emotional' };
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

export default function BentSheet({
    personaId,
    name,
    bent,
    tack,
    onChange,
}: {
    personaId?: string | null;
    name: string;
    bent: Bent;
    tack: Bent;
    onChange: (build: Build) => void;
}) {
    const catalogue =
        useGetPersonaBents({
            query: { staleTime: Number.POSITIVE_INFINITY },
        }).data?.data ?? null;
    const kept = useGetPersonaIdBent(personaId ?? '').data;
    const read = kept?.status === 200 ? kept.data : null;

    const held = settle({ bent, tack });
    const set = (next: Build) => onChange(settle(next));
    const build = buildOf(catalogue, held);
    const seen =
        held.bent === 'Unset' && read && read.bent !== 'Unset'
            ? buildOf(catalogue, { bent: read.bent, tack: read.tack })
            : null;
    const lands = build ?? seen;
    const kind = catalogue?.bents.find((k) => k.bent === held.bent);
    const tone = build ? gradeTone(build.grade) : null;
    const who = name.trim().split(' ')[0] || 'This one';

    return (
        <Stack gap="md">
            <Text as="p" tone="muted">
                What gets to them: how a moment lands, what stays with them and
                where their mind goes. The World weighs with it; they never read
                it themselves.
            </Text>
            <Columns gap="lg" narrowBelow={520}>
                {catalogue ? (
                    <Columns.Column weight={0.9} minWidth="276px" gap="xs">
                        <AxisPad
                            label="Class"
                            xAxis={X_AXIS}
                            yAxis={Y_AXIS}
                            zAxis={Z_AXIS}
                            points={points(catalogue)}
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
                            Pick a class. Pick a second to multiclass. Pick one
                            again to drop it.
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
                        hint="A second one they taught themselves on top. It takes them effort."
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
                                {tone ? (
                                    <StatusText as="span" tone={tone}>
                                        {gradeLabel(build.grade)}
                                    </StatusText>
                                ) : (
                                    <Text tone="muted">
                                        {gradeLabel(build.grade)}
                                    </Text>
                                )}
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
                                        label: 'Stamina in company',
                                        value: (
                                            <Meter
                                                tone="go"
                                                value={Number(build.stamina)}
                                                label="Stamina in company"
                                            />
                                        ),
                                    },
                                ]}
                            />
                        </Stack>
                    ) : (
                        <Text as="p" tone="muted">
                            {seen && read
                                ? `Not set. The World read ${buildName({ bent: read.bent, tack: read.tack })} off who they are; the pad shows where that lands.`
                                : 'Not set. The World reads it off who they are. Pick a class to set it yourself, or roll for one.'}
                        </Text>
                    )}
                </Columns.Column>
            </Columns>
            <Stack direction="row" gap="sm" wrap>
                <CommandButton
                    type="button"
                    disabled={!catalogue}
                    onClick={() => catalogue && set(roll(catalogue))}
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
            {read?.standpoint && read.bent !== 'Unset' ? (
                <Text as="p" tone="muted">
                    {read.authored ? 'As set' : 'Read off the sheet'}:{' '}
                    {read.tack === 'Unset'
                        ? BENT_NAMES[read.bent]
                        : `${BENT_NAMES[read.bent]}, with ${BENT_NAMES[read.tack]} on top`}
                    . {read.standpoint}
                </Text>
            ) : null}
        </Stack>
    );
}
