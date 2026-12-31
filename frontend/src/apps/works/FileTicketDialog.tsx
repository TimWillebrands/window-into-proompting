import {
    ComboBox,
    CommandButton,
    Dialog,
    FieldRow,
    Icon,
    Stack,
    StatusText,
    TextArea,
    TextBox,
} from '@partytown/ui';
import { useId, useState } from 'react';
import { WORLD_ID } from '../../lib/world';
import { refusal } from '../messenger/conversations';
import { ticketFrom, useFileTicket } from './works-api';
import { ON_AUTO, useWorksDesk } from './works-context';

export default function FileTicketDialog({
    onClose,
    onFiled,
}: {
    onClose: () => void;
    onFiled: (number: string) => void;
}) {
    const form = useId();
    const file = useFileTicket();
    const { onAuto } = useWorksDesk();
    const [kind, setKind] = useState('bug');
    const [title, setTitle] = useState('');
    const [body, setBody] = useState('');
    const [doneWhen, setDoneWhen] = useState('');
    const ready = !onAuto && title.trim().length >= 4 && !!body.trim();

    return (
        <Dialog
            contained
            title="File a ticket"
            icon={<Icon name="clipboard" />}
            onClose={onClose}
            className="w-[460px] max-w-full"
            buttons={
                <>
                    <CommandButton
                        isDefault
                        type="submit"
                        form={form}
                        disabled={!ready || file.isPending}
                    >
                        {file.isPending ? 'Filing…' : 'File it'}
                    </CommandButton>
                    <CommandButton type="button" onClick={onClose}>
                        Cancel
                    </CommandButton>
                </>
            }
        >
            <Stack
                as="form"
                id={form}
                gap="md"
                onSubmit={(e) => {
                    e.preventDefault();
                    if (!ready || file.isPending) return;
                    file.mutate(
                        {
                            partyId: WORLD_ID,
                            data: {
                                title: title.trim(),
                                body: body.trim(),
                                doneWhen: doneWhen.trim() || null,
                                kind,
                            },
                        },
                        {
                            onSuccess: (res) =>
                                onFiled(String(ticketFrom(res).ticket.number)),
                        },
                    );
                }}
            >
                <FieldRow label="In one line" layout="stacked">
                    <TextBox
                        value={title}
                        maxLength={120}
                        placeholder="The kettle can't be picked up"
                        onChange={(e) => setTitle(e.currentTarget.value)}
                    />
                </FieldRow>
                <FieldRow label="It's" layout="stacked">
                    <ComboBox
                        value={kind}
                        onChange={(e) => setKind(e.currentTarget.value)}
                        options={[
                            { value: 'bug', label: 'something broken' },
                            { value: 'feature', label: 'something missing' },
                            { value: 'chore', label: 'upkeep' },
                        ]}
                    />
                </FieldRow>
                <FieldRow
                    label="What happens, and what you'd want"
                    layout="stacked"
                >
                    <TextArea
                        rows={5}
                        maxLength={6000}
                        value={body}
                        onChange={(e) => setBody(e.currentTarget.value)}
                    />
                </FieldRow>
                <FieldRow
                    label="Done when"
                    layout="stacked"
                    hint="How anyone can see it's finished. You can leave this empty."
                >
                    <TextArea
                        rows={2}
                        maxLength={1000}
                        value={doneWhen}
                        onChange={(e) => setDoneWhen(e.currentTarget.value)}
                    />
                </FieldRow>
                {onAuto && <StatusText tone="caution">{ON_AUTO}</StatusText>}
                {file.error && (
                    <StatusText tone="danger">
                        {refusal(file.error, "The ticket couldn't be filed.")}
                    </StatusText>
                )}
            </Stack>
        </Dialog>
    );
}
