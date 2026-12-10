import type { RealtimeChatMessage } from './realtime-store';
import { type GapVariant, useGapVariant } from './time-gaps.prototype';

const MIN = 60_000;

const today = (h: number, m: number, daysAgo = 0) => {
    const d = new Date();
    d.setDate(d.getDate() - daysAgo);
    d.setHours(h, m, 0, 0);
    return d.getTime();
};

export function gappyTranscript(
    chatGroupId: string,
    me: string,
    them: string,
    third: string = them,
): { messages: RealtimeChatMessage[]; seenAt: number } {
    const now = Date.now();
    const script: Array<[number, string, string]> = [
        [
            today(20, 10, 2),
            them,
            'that film was so much better than the trailer',
        ],
        [today(20, 11, 2), me, 'the bit with the lighthouse!!'],
        [today(20, 12, 2), them, 'I keep thinking about it'],
        [
            today(20, 24, 2),
            third,
            'are you two still talking about the lighthouse',
        ],
        [today(20, 25, 2), them, 'yes and we will not stop'],
        [today(9, 5, 1), them, 'morning. coffee at the corner?'],
        [today(9, 6, 1), me, 'give me twenty minutes'],
        [today(9, 7, 1), them, 'deal'],
        [today(9, 52, 1), them, 'they were out of oat milk, sorry'],
        [today(9, 53, 1), me, 'a tragedy. I will survive'],
        [today(22, 40, 1), third, 'anyone still up?'],
        [today(22, 44, 1), them, 'barely'],
        [now - 180 * MIN, me, 'did you ever call about the flat?'],
        [now - 179 * MIN, them, 'not yet, the line was busy all morning'],
        [now - 140 * MIN, them, 'ok I got through. viewing on thursday'],
        [now - 139 * MIN, them, 'can you come with me?'],
        [now - 12 * MIN, me, 'sorry, was in a meeting. yes of course'],
        [now - 11 * MIN, them, 'you are the best'],
        [
            now - 4 * MIN,
            them,
            'bring the good mugs, we can have tea on the stairs',
        ],
        [now - 3 * MIN, me, '<3'],
    ];
    const messages = script.map(([sendAt, senderId, content], i) => ({
        chatGroupId,
        messageId: 1000 + i,
        content,
        reasoning: null,
        appraisal: null,
        error: null,
        senderType: senderId === me ? 'user' : 'assistant',
        senderId,
        sendAt,
        metadata: null,
        generationEvents: [],
    }));
    return { messages, seenAt: now - 160 * MIN };
}

export const showVariant = (variant: GapVariant) =>
    useGapVariant.setState({ variant });
