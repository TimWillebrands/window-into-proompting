import { Icon, Window } from '@partytown/ui';
import type { Meta, StoryObj } from '@storybook/react-vite';
import { expect, fn, userEvent, waitFor } from 'storybook/test';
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
