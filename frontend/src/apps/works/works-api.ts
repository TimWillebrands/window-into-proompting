import { type QueryClient, useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import {
    getGetWorldsPartyIdWorksQueryKey,
    getGetWorldsPartyIdWorksTicketsNumberQueryKey,
    type getWorldsPartyIdWorks,
    type getWorldsPartyIdWorksStintsIdLines,
    type getWorldsPartyIdWorksTicketsNumber,
    useGetWorldsPartyIdMessenger,
    useGetWorldsPartyIdWorks,
    useGetWorldsPartyIdWorksStintsIdLines,
    useGetWorldsPartyIdWorksTicketsNumber,
    usePostWorldsPartyIdWorksStintsIdStop,
    usePostWorldsPartyIdWorksTickets,
    usePostWorldsPartyIdWorksTicketsNumberComments,
    usePostWorldsPartyIdWorksTicketsNumberMove,
} from '#api/party-zone';
import { useRealtimeConnectionStatus } from '#lib/realtime-store';
import type { ProblemDetailsError } from '../../api/custom-fetch';
import type { BenchLine } from '../../api/model/benchLine';
import type { TicketDetail } from '../../api/model/ticketDetail';
import { usePlayerSession, useWorldEvents, WORLD_ID } from '../../lib/world';
import type { WorldEventData } from '../../lib/world-bus';
import { mergeLines } from './works-lib';

type Answer<T extends (...args: never[]) => unknown> = Awaited<ReturnType<T>>;

export const ticketFrom = (res: { data: unknown }) => res.data as TicketDetail;

const refreshWorks = (queryClient: QueryClient) => {
    const [root] = getGetWorldsPartyIdWorksQueryKey(WORLD_ID);
    return queryClient.invalidateQueries({
        predicate: (q) =>
            typeof q.queryKey[0] === 'string' && q.queryKey[0].startsWith(root),
    });
};

export function useWorks() {
    const queryClient = useQueryClient();
    const connection = useRealtimeConnectionStatus(WORLD_ID);
    const dropped = useRef(false);
    useEffect(() => {
        if (connection === 'reconnecting') dropped.current = true;
        if (connection !== 'connected' || !dropped.current) return;
        dropped.current = false;
        void refreshWorks(queryClient);
    }, [connection, queryClient]);

    const { data, error, refetch } = useGetWorldsPartyIdWorks<
        Answer<typeof getWorldsPartyIdWorks>,
        ProblemDetailsError
    >(WORLD_ID);
    return { works: data?.data, error, retry: () => void refetch() };
}

export function useTicket(number: string) {
    const { data, error, refetch } = useGetWorldsPartyIdWorksTicketsNumber<
        Answer<typeof getWorldsPartyIdWorksTicketsNumber>,
        ProblemDetailsError
    >(WORLD_ID, Number(number));
    return {
        detail: data && ticketFrom(data),
        error,
        retry: () => void refetch(),
    };
}

export function useStintLines(stint: string) {
    const [lines, setLines] = useState<readonly BenchLine[]>([]);
    const { data, error, isPending, refetch } =
        useGetWorldsPartyIdWorksStintsIdLines<
            Answer<typeof getWorldsPartyIdWorksStintsIdLines>,
            ProblemDetailsError
        >(WORLD_ID, stint, { query: { refetchOnMount: 'always' } });
    const history = data?.data as BenchLine[] | undefined;
    useEffect(() => {
        if (history) setLines((held) => mergeLines(held, history, stint));
    }, [history, stint]);

    useWorldEvents((envelope) => {
        const { kind, payload } = (envelope.data ?? {}) as WorldEventData;
        if (kind !== 'works') return;
        const incoming = (payload as { lines?: BenchLine[] }).lines;
        if (incoming) setLines((held) => mergeLines(held, incoming, stint));
    });

    return { lines, error, loading: isPending, retry: () => void refetch() };
}

function useKeepTicket() {
    const queryClient = useQueryClient();
    return {
        mutation: {
            onSuccess: (res: { data: unknown }) => {
                const { number } = ticketFrom(res).ticket;
                queryClient.setQueryData(
                    getGetWorldsPartyIdWorksTicketsNumberQueryKey(
                        WORLD_ID,
                        Number(number),
                    ),
                    res,
                );
                void queryClient.invalidateQueries({
                    queryKey: getGetWorldsPartyIdWorksQueryKey(WORLD_ID),
                });
            },
        },
    };
}

export const useFileTicket = () =>
    usePostWorldsPartyIdWorksTickets<ProblemDetailsError>(useKeepTicket());

export const useCommentOnTicket = () =>
    usePostWorldsPartyIdWorksTicketsNumberComments<ProblemDetailsError>(
        useKeepTicket(),
    );

export const useMoveTicket = () =>
    usePostWorldsPartyIdWorksTicketsNumberMove<ProblemDetailsError>(
        useKeepTicket(),
    );

export function useStopStint() {
    const queryClient = useQueryClient();
    return usePostWorldsPartyIdWorksStintsIdStop<ProblemDetailsError>({
        mutation: { onSettled: () => void refreshWorks(queryClient) },
    });
}

export function useChannelListing(
    channelId: string | null,
    memberId: string | undefined,
) {
    const signedIn = usePlayerSession((s) => !!s.userId);
    const enabled = signedIn && !!channelId && !!memberId;
    const { data, isPending } = useGetWorldsPartyIdMessenger(
        WORLD_ID,
        { personaId: memberId },
        { query: { enabled } },
    );
    return {
        room: data?.data.find((c) => c.chatGroupId === channelId),
        checking: enabled && isPending,
    };
}
