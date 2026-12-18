import { FieldRow, GroupBox, StatusText, Text, TextArea } from '@partytown/ui';
import { useGetPersonaIdCarries } from '#api/party-zone';
import {
    type Carried,
    type CarriedField,
    coversNoSore,
    KNOT_LINE_MAX,
    LENS_MAX,
    leavesSomeToTheWorld,
    readBack,
} from '../carries';

type Field = {
    field: CarriedField;
    label: string;
    about: string;
    max: number;
    rows: number;
};

const KNOT: Field[] = [
    {
        field: 'sore',
        label: 'Sore',
        about: "The one thing in their life that isn't settled and still hurts when touched",
        max: KNOT_LINE_MAX,
        rows: 3,
    },
    {
        field: 'cover',
        label: 'Cover',
        about: 'What they do instead of feeling it',
        max: KNOT_LINE_MAX,
        rows: 2,
    },
    {
        field: 'want',
        label: 'Want',
        about: "What's under it",
        max: KNOT_LINE_MAX,
        rows: 2,
    },
];

const LENS: Field = {
    field: 'lens',
    label: 'Lens',
    about: 'How they see things',
    max: LENS_MAX,
    rows: 2,
};

export default function CarriesSheet({
    personaId,
    value,
    onChange,
}: {
    personaId?: string | null;
    value: Carried;
    onChange: (next: Carried) => void;
}) {
    const kept = useGetPersonaIdCarries(personaId ?? '');
    const reading = !!personaId && kept.isPending;
    const carries = kept.data?.status === 200 ? kept.data.data : null;
    const said = readBack(value, carries);
    const row = ({ field, label, about, max, rows }: Field) => (
        <FieldRow key={field} label={label} hint={said[field]}>
            <TextArea
                rows={rows}
                maxLength={max}
                value={value[field]}
                placeholder={about}
                onChange={(event) =>
                    onChange({ ...value, [field]: event.currentTarget.value })
                }
            />
        </FieldRow>
    );

    return (
        <GroupBox title="What they carry">
            <Text as="p" tone="muted">
                Leave these empty and the World reads them off the sheet. Each
                is one sentence written to them: “You…”
            </Text>
            {KNOT.map(row)}
            {coversNoSore(value) ? (
                <StatusText>
                    Cover and Want only count with a Sore. Without one they
                    aren't saved.
                </StatusText>
            ) : null}
            {row(LENS)}
            {reading ? (
                <Text as="p" tone="muted">
                    Reading the sheet…
                </Text>
            ) : !carries?.read && leavesSomeToTheWorld(value) ? (
                <Text as="p" tone="muted">
                    Nothing read off the sheet yet.
                </Text>
            ) : null}
        </GroupBox>
    );
}
