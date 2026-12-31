import {
    CommandButton,
    Dialog,
    Icon,
    Stack,
    StatusText,
    Text,
} from '@partytown/ui';
import { useState } from 'react';
import type { ProblemDetailsError } from '../../api/custom-fetch';
import type { StintSummary } from '../../api/model/stintSummary';
import { WORLD_ID } from '../../lib/world';
import { refusal } from '../messenger/conversations';
import { useStopStint } from './works-api';
import { stintDoing } from './works-lib';

const failed = (error: ProblemDetailsError) =>
    Number(error.status) === 404
        ? 'This sitting is over already.'
        : Number(error.status) === 503
          ? "The benches didn't answer, so nobody knows whether it stopped. Look again in a minute."
          : refusal(error, "It couldn't be stopped.");

export default function StopStint({ stint }: { stint: StintSummary }) {
    const [asking, setAsking] = useState(false);
    const stop = useStopStint();
    return (
        <>
            <CommandButton
                size="small"
                tone="danger"
                disabled={stop.isPending || stop.isSuccess}
                onClick={() => setAsking(true)}
            >
                {stop.isSuccess ? 'Stopping…' : 'Stop'}
            </CommandButton>
            {asking && (
                <Dialog
                    contained
                    title={`Stop ${stint.name}`}
                    icon={<Icon name="stop" />}
                    onClose={() => setAsking(false)}
                    className="w-[340px] max-w-full"
                    buttons={
                        <>
                            <CommandButton
                                tone="danger"
                                type="button"
                                disabled={stop.isPending}
                                onClick={() =>
                                    stop.mutate(
                                        { partyId: WORLD_ID, id: stint.id },
                                        { onSuccess: () => setAsking(false) },
                                    )
                                }
                            >
                                Stop
                            </CommandButton>
                            <CommandButton
                                type="button"
                                onClick={() => setAsking(false)}
                            >
                                Cancel
                            </CommandButton>
                        </>
                    }
                >
                    <Stack gap="md">
                        <Text as="p">
                            {stint.name} is {stintDoing(stint)}. Stopping ends
                            this sitting before it's finished.
                        </Text>
                        {stop.error && (
                            <StatusText tone="danger">
                                {failed(stop.error)}
                            </StatusText>
                        )}
                    </Stack>
                </Dialog>
            )}
        </>
    );
}
