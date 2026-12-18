import { Icon, Window } from '@partytown/ui';
import type { Meta, StoryObj } from '@storybook/react-vite';
import { expect, fn, mocked, userEvent, waitFor } from 'storybook/test';
import { usePutPersonaId } from '#api/party-zone';
import PersonaEditor from './PersonaEditor';

const meta = {
    title: 'Personas/PersonaEditor',
    component: PersonaEditor,
    parameters: {
        layout: 'centered',
    },
    globals: { backgrounds: { value: 'window-body' } },
    args: { onDeleted: fn() },
    decorators: [
        (Story) => (
            <Window
                title="Persona Manager"
                icon={<Icon name="personas" />}
                className="w-[600px]"
                bodyClassName="overflow-auto"
            >
                <div className="p-3">
                    <Story />
                </div>
            </Window>
        ),
    ],
} satisfies Meta<typeof PersonaEditor>;

export default meta;
type Story = StoryObj<typeof meta>;

export const Populated: Story = {
    args: {
        persona: {
            id: 'persona-1',
            name: 'Indie Hacker Girl',
            bio: 'Sharp-witted millennial, builds fast.',
            systemPrompt: 'You are Denise. Brief, critical, action-led.',
        },
    },
};

export const Empty: Story = {
    args: {
        persona: {
            id: 'new-persona',
            name: '',
            bio: null,
            systemPrompt: '',
        },
    },
};

export const WithBent: Story = {
    args: {
        persona: {
            id: 'persona-2',
            name: 'Wessel Kramer',
            bio: 'Night porter with a theory about tide tables.',
            systemPrompt: 'You are Wessel. You watch the lobby like a film.',
            bent: 'Schizo',
            tack: 'Empath',
        },
    },
};

const press = async (
    canvas: {
        getByRole: (role: string, options: { name: string }) => HTMLElement;
    },
    name: string,
    keys: string,
) => {
    canvas.getByRole('slider', { name }).focus();
    await userEvent.keyboard(keys);
};

export const GrowingAShapeOnThePad: Story = {
    args: { ...Populated.args },
    play: async ({ canvas }) => {
        await waitFor(() =>
            expect(
                canvas.getByText(/^Not set\. The World reads it/),
            ).toBeVisible(),
        );
        await press(canvas, 'Schizo', '{PageUp>3/}');
        await expect(
            canvas.getByRole('heading', { name: 'Kinda Schizo' }),
        ).toBeVisible();
        await press(canvas, 'Schizo (bent)', '{PageUp>4/}');
        await expect(
            canvas.getByRole('slider', { name: 'Schizo (bent)' }),
        ).toHaveAttribute('aria-valuenow', '70');
        await expect(
            canvas.getByRole('heading', { name: 'Schizo' }),
        ).toBeVisible();
        await expect(canvas.getByText('Single leaning')).toBeVisible();

        await press(canvas, 'Empath', '{PageUp>4/}');
        await expect(canvas.getByText('Harmonious')).toBeVisible();
        await expect(
            canvas.getByRole('heading', { name: 'Schizo → Empath' }),
        ).toBeVisible();

        await userEvent.click(canvas.getByRole('button', { name: 'Flip' }));
        await expect(
            canvas.getByRole('heading', { name: 'Empath → Schizo' }),
        ).toBeVisible();
        await expect(
            canvas.getByRole('slider', { name: 'Empath (bent)' }),
        ).toHaveAttribute('aria-valuenow', '70');

        await press(canvas, 'Empath (bent)', '{End}');
        await expect(
            canvas.getByRole('heading', { name: 'Schizo' }),
        ).toBeVisible();
        await expect(
            canvas.getByRole('button', { name: 'Flip' }),
        ).toBeDisabled();
    },
};

export const ASecretBuild: Story = {
    args: { ...Populated.args },
    play: async ({ canvas }) => {
        await waitFor(() =>
            expect(
                canvas.getByText(/^Not set\. The World reads it/),
            ).toBeVisible(),
        );
        await press(canvas, 'Normie', '{PageUp>9/}');
        await expect(
            canvas.getByRole('heading', { name: 'Full-on Normie' }),
        ).toBeVisible();
        await press(canvas, 'Normie (bent)', '{Home}');
        await expect(
            canvas.getByRole('heading', { name: 'NPC' }),
        ).toBeVisible();
        await expect(
            canvas.getByText('Secret build: Full-on Normie'),
        ).toBeVisible();
        await press(canvas, 'Psycho', '{Home}');
        await expect(
            canvas.getByRole('heading', { name: 'Stepford' }),
        ).toBeVisible();
    },
};

export const RollingAShape: Story = {
    args: { ...Populated.args },
    play: async ({ canvas }) => {
        await userEvent.click(canvas.getByRole('button', { name: 'Roll' }));
        await waitFor(() =>
            expect(
                canvas.getByRole('meter', { name: 'Stamina in group chatter' }),
            ).toBeVisible(),
        );
        await expect(
            canvas.getByRole('slider', { name: /\(bent\)$/ }),
        ).toBeVisible();

        await userEvent.click(
            canvas.getByRole('button', { name: 'Read off the sheet' }),
        );
        await expect(
            canvas.getByText(/^Not set\. The World reads it/),
        ).toBeVisible();
        await expect(
            canvas.queryByRole('slider', { name: /\(bent\)$/ }),
        ).toBeNull();
        await expect(
            canvas.getByRole('button', { name: 'Flip' }),
        ).toBeDisabled();
    },
};

export const ReadOffTheSheet: Story = {
    args: {
        persona: {
            id: 'persona-3',
            name: 'Mirte de Wit',
            bio: 'Signaller on the night line.',
            systemPrompt: 'You are Mirte. Exact, dry, kind in a practical way.',
        },
    },
    play: async ({ canvas }) => {
        await waitFor(() =>
            expect(
                canvas.getByText(/The World read Autist off who they are/),
            ).toBeVisible(),
        );
        await expect(
            canvas.getByText(/^Read off the sheet: Autist\./),
        ).toBeVisible();
    },
};

export const SuggestedTack: Story = {
    args: { ...ReadOffTheSheet.args },
    play: async ({ canvas }) => {
        await waitFor(() =>
            expect(canvas.getByText('Grew in play: Empath.')).toBeVisible(),
        );
        await expect(canvas.getByText(/the timetable holds/)).toBeVisible();
        await userEvent.click(
            canvas.getByRole('button', { name: 'Grow Empath into a tack' }),
        );
        await expect(
            canvas.getByRole('slider', { name: 'Autist (bent)' }),
        ).toHaveAttribute('aria-valuenow', '70');
        await expect(
            canvas.getByRole('slider', { name: 'Empath (tack)' }),
        ).toHaveAttribute('aria-valuenow', '45');
        await expect(
            canvas.getByRole('heading', { name: 'Autist → Empath' }),
        ).toBeVisible();
        await expect(canvas.getByText(/^Updating standpoint/)).toBeVisible();
        await expect(canvas.queryByText(/the timetable holds/)).toBeNull();
    },
};

export const CastBalance: Story = {
    args: { ...WithBent.args },
    play: async ({ canvas }) => {
        await waitFor(() =>
            expect(
                canvas.getByText(/Nobody else has this leaning/),
            ).toBeVisible(),
        );
        await userEvent.click(
            canvas.getByRole('button', { name: /Saved cast/ }),
        );
        await expect(canvas.getByText('Mirte de Wit')).toBeVisible();
        await expect(canvas.getByText(/the regulars on board/)).toBeVisible();
        await userEvent.click(
            canvas.getByRole('button', { name: 'Read off the sheet' }),
        );
        await expect(canvas.getByText(/^Updating standpoint/)).toBeVisible();
        await expect(canvas.queryByText(/Wessel watches/)).toBeNull();
    },
};

export const CarriesReadOffTheSheet: Story = {
    args: { ...ReadOffTheSheet.args },
    play: async ({ canvas }) => {
        const sore = canvas.getByRole('textbox', { name: 'Sore' });
        await expect(sore).toHaveValue('');
        await expect(sore).toHaveAccessibleDescription(
            /^Read off the sheet: You let the 4:10 through/,
        );
        await expect(
            canvas.getByRole('textbox', { name: 'Cover' }),
        ).toHaveAccessibleDescription(
            'Read off the sheet: You go over the rules out loud until the talk moves on.',
        );
        await expect(
            canvas.getByRole('textbox', { name: 'Want' }),
        ).toHaveAccessibleDescription(/^Read off the sheet: You want someone/);
        await expect(
            canvas.getByRole('textbox', { name: 'Lens' }),
        ).toHaveAccessibleDescription(
            /^Read off the sheet: You read a room as a junction/,
        );
        await expect(
            canvas.queryByText('Nothing read off the sheet yet.'),
        ).toBeNull();

        await userEvent.type(sore, 'You missed the last train home once.');
        await expect(canvas.queryByText(/You let the 4:10 through/)).toBeNull();
        await expect(canvas.queryByText(/You go over the rules/)).toBeNull();
        await expect(
            canvas.getByText(/^Read off the sheet: You read a room/),
        ).toBeVisible();
    },
};

export const NothingSoreOnTheSheet: Story = {
    args: { ...WithBent.args },
    play: async ({ canvas }) => {
        await expect(
            canvas.getByRole('textbox', { name: 'Sore' }),
        ).toHaveAccessibleDescription(
            'The World found nothing sore on the sheet.',
        );
        await expect(
            canvas.getByRole('textbox', { name: 'Cover' }),
        ).toHaveAccessibleDescription('');
        await expect(
            canvas.getByRole('textbox', { name: 'Lens' }),
        ).toHaveAccessibleDescription(
            /^Read off the sheet: You take a lobby in as a film/,
        );
    },
};

export const AuthoredKnotAndLens: Story = {
    args: {
        persona: {
            id: 'persona-4',
            name: 'Sanne Vos',
            bio: 'Runs the corner bakery her mother started.',
            systemPrompt: 'You are Sanne. Warm, quick, up at four.',
            knot: {
                sore: 'You sold the recipe book to pay the rent and told your mother it was lost.',
                cover: 'You feed people until they stop asking.',
                want: 'You want to be told the bakery is yours anyway.',
            },
            lens: 'You weigh a person like dough: what they need and how long.',
        },
    },
    play: async ({ canvas }) => {
        await expect(canvas.getByRole('textbox', { name: 'Sore' })).toHaveValue(
            'You sold the recipe book to pay the rent and told your mother it was lost.',
        );
        await expect(canvas.getByRole('textbox', { name: 'Lens' })).toHaveValue(
            'You weigh a person like dough: what they need and how long.',
        );
        await expect(canvas.queryByText(/^Read off the sheet: You/)).toBeNull();
        await expect(
            canvas.queryByText('Nothing read off the sheet yet.'),
        ).toBeNull();

        await userEvent.click(
            canvas.getByRole('button', { name: 'Save Changes' }),
        );
        const save = mocked(usePutPersonaId).mock.results.at(-1)?.value;
        await expect(save.mutate).toHaveBeenCalledWith({
            id: 'persona-4',
            data: expect.objectContaining({
                knot: {
                    sore: 'You sold the recipe book to pay the rent and told your mother it was lost.',
                    cover: 'You feed people until they stop asking.',
                    want: 'You want to be told the bakery is yours anyway.',
                },
                lens: 'You weigh a person like dough: what they need and how long.',
            }),
        });
    },
};

export const CoverWithoutASore: Story = {
    args: { ...Populated.args },
    play: async ({ canvas }) => {
        await waitFor(() =>
            expect(
                canvas.getByText('Nothing read off the sheet yet.'),
            ).toBeVisible(),
        );
        await expect(
            canvas.queryByText(/^Cover and Want only count with a Sore/),
        ).toBeNull();

        await userEvent.type(
            canvas.getByRole('textbox', { name: 'Cover' }),
            'You make it a joke.',
        );
        await expect(
            canvas.getByText(/^Cover and Want only count with a Sore/),
        ).toBeVisible();
        await expect(
            canvas.getByRole('textbox', { name: 'Cover' }),
        ).not.toBeInvalid();

        await userEvent.click(
            canvas.getByRole('button', { name: 'Save Changes' }),
        );
        const dropped = mocked(usePutPersonaId).mock.results.at(-1)?.value;
        await expect(dropped.mutate).toHaveBeenCalledWith({
            id: 'persona-1',
            data: expect.objectContaining({ knot: null, lens: null }),
        });

        await userEvent.type(
            canvas.getByRole('textbox', { name: 'Sore' }),
            'You shipped the first one too early.',
        );
        await expect(
            canvas.queryByText(/^Cover and Want only count with a Sore/),
        ).toBeNull();
        await userEvent.click(
            canvas.getByRole('button', { name: 'Save Changes' }),
        );
        const kept = mocked(usePutPersonaId).mock.results.at(-1)?.value;
        await expect(kept.mutate).toHaveBeenCalledWith({
            id: 'persona-1',
            data: expect.objectContaining({
                knot: {
                    sore: 'You shipped the first one too early.',
                    cover: 'You make it a joke.',
                    want: '',
                },
                lens: null,
            }),
        });
    },
};
