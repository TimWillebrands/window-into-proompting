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

export const PickingABuildOnThePad: Story = {
    args: { ...Populated.args },
    play: async ({ canvas }) => {
        await waitFor(() =>
            expect(
                canvas.getByText(/^Not set\. The World reads it/),
            ).toBeVisible(),
        );
        await userEvent.click(canvas.getByRole('button', { name: 'Schizo' }));
        await expect(
            canvas.getByRole('combobox', { name: 'Bent' }),
        ).toHaveValue('Schizo');
        await expect(canvas.getByText('Solo class')).toBeVisible();

        await userEvent.click(canvas.getByRole('button', { name: 'Empath' }));
        await expect(
            canvas.getByRole('combobox', { name: 'Tack' }),
        ).toHaveValue('Empath');
        await expect(canvas.getByText('Grade S+')).toBeVisible();
        await expect(
            canvas.getByRole('heading', { name: 'Schizo → Empath' }),
        ).toBeVisible();

        await userEvent.click(canvas.getByRole('button', { name: 'Flip' }));
        await expect(
            canvas.getByRole('heading', { name: 'Empath → Schizo' }),
        ).toBeVisible();

        await userEvent.click(
            canvas.getByRole('button', { name: 'Empath (bent)' }),
        );
        await expect(
            canvas.getByRole('heading', { name: 'Schizo' }),
        ).toBeVisible();
        await expect(
            canvas.getByRole('button', { name: 'Flip' }),
        ).toBeDisabled();
    },
};

export const RollingABuild: Story = {
    args: { ...Populated.args },
    play: async ({ canvas }) => {
        await userEvent.click(canvas.getByRole('button', { name: 'Roll' }));
        await expect(
            canvas.getByRole('combobox', { name: 'Bent' }),
        ).not.toHaveValue('Unset');
        await waitFor(() =>
            expect(
                canvas.getByRole('meter', { name: 'Stamina in company' }),
            ).toBeVisible(),
        );

        await userEvent.click(
            canvas.getByRole('button', { name: 'Read off the sheet' }),
        );
        await expect(
            canvas.getByRole('combobox', { name: 'Bent' }),
        ).toHaveValue('Unset');
        await expect(
            canvas.getByRole('combobox', { name: 'Tack' }),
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
