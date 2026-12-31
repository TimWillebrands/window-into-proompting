import type { Kind } from './types.ts';

interface Field {
    type: 'string' | 'integer';
    description?: string;
    enum?: string[];
}

export interface Tool {
    name: string;
    description: string;
    in: Kind[];
    fields: Record<string, Field>;
    optional?: string[];
}

export type Args = Record<string, unknown>;

const Everywhere: Kind[] = ['build', 'review', 'sort', 'look'];
const text = (description?: string): Field => ({ type: 'string', ...(description && { description }) });
const oneOf = (options: string[], description?: string): Field => ({ ...text(description), enum: options });
const TicketNumber: Field = { type: 'integer', description: 'The ticket number. Leave it out for the one in hand.' };
const TicketKind = oneOf(['bug', 'feature', 'chore']);
const DoneWhen = text("How anyone can tell it's done.");

export const Tools: Tool[] = [
    { name: 'ticket_show', description: 'Read a ticket: what it says, who reported it, its comments.', in: Everywhere, fields: { number: TicketNumber }, optional: ['number'] },
    {
        name: 'ticket_list', description: 'The tickets on the tracker.', in: Everywhere, optional: ['status'],
        fields: { status: oneOf(['inbox', 'ready', 'doing', 'review', 'waiting', 'merged', 'live', 'dropped'], 'Only tickets with this status.') },
    },
    { name: 'ticket_comment', description: 'Put a comment on a ticket, for whoever reads it next.', in: Everywhere, fields: { number: TicketNumber, text: text() }, optional: ['number'] },
    {
        name: 'ticket_file', description: 'File a new ticket for something you found that should be different. Look whether it is there already first.', in: Everywhere,
        fields: { title: text(), body: text("What is wrong or missing, and how you know."), done_when: DoneWhen, kind: TicketKind },
    },
    {
        name: 'ticket_sort', description: 'Decide on a ticket from the inbox: ready to be built, or dropped. Title, body, done_when and kind replace what is there.', in: ['sort'],
        fields: { number: { type: 'integer' }, decision: oneOf(['ready', 'drop']), title: text(), body: text(), done_when: DoneWhen, kind: TicketKind, reason: text() },
        optional: ['title', 'body', 'done_when', 'kind'],
    },
    {
        name: 'put_down', description: "Put the ticket down without finishing it, and get up from your desk. What you did stays on the branch.", in: ['build', 'review'],
        fields: {
            reason: text('What you found, how far you got, and what is in the way.'),
            needs: oneOf(['nothing', 'colleague', 'the One', 'another ticket'], 'What it takes before it can go on.'),
            ticket: { type: 'integer', description: 'With "another ticket": the number of the one that has to land first.' },
        },
        optional: ['ticket'],
    },
    { name: 'team_read', description: 'The last messages in the team channel.', in: Everywhere, fields: {} },
    {
        name: 'team_say', description: 'Say something in the team channel. It goes out word for word.', in: Everywhere,
        fields: { text: text('What you say, the way you talk to them: short, and in the language they use there.') },
    },
    {
        name: 'hand_in', description: 'Hand in what you committed on your branch: it goes out as a pull request. It ends your work on the ticket for now.', in: ['build'],
        fields: { title: text('The pull request title, plain engineering English.'), body: text('What changes and why, and how you checked it.') },
    },
    {
        name: 'give_verdict', description: 'Give your verdict on the work in front of you. It goes on the pull request and into the team channel under your name. It ends the review.', in: ['review'],
        fields: { verdict: oneOf(['approve', 'changes']), body: text('What you looked at, what you ran, and what has to change, with file and line.') },
    },
];

export const schemaOf = (tool: Tool) => ({
    type: 'object',
    properties: tool.fields,
    required: Object.keys(tool.fields).filter((f) => !tool.optional?.includes(f)),
});

export function check(tool: Tool, args: Args): Args | string {
    const kept: Args = {};
    for (const [name, field] of Object.entries(tool.fields)) {
        const value = args[name];
        if (value === undefined || value === null || value === '') {
            if (tool.optional?.includes(name)) continue;
            return `${name} is missing.`;
        }
        if (field.type === 'integer' ? !Number.isSafeInteger(value) : typeof value !== 'string') return `${name} has to be ${field.type === 'integer' ? 'a whole number' : 'text'}.`;
        if (field.enum && !field.enum.includes(value as string)) return `${name} is one of: ${field.enum.join(', ')}.`;
        kept[name] = value;
    }
    return kept;
}
