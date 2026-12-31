import { useGetPartyIdChatGroups } from '#api/party-zone';
import { usePlayerId, WORLD_ID } from '../../lib/world';
import { mayChangeMembers } from './conversations';

export function useMayChangeMembers() {
    const playerId = usePlayerId();
    const { data, isPending } = useGetPartyIdChatGroups(WORLD_ID, {
        query: { enabled: !!playerId },
    });
    return (chat: { chatGroupId: string; kind: string }) =>
        mayChangeMembers(chat, isPending ? undefined : (data?.data ?? []));
}
