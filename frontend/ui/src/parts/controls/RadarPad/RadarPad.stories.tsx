import type { Meta, StoryObj } from '@storybook/react-vite';
import { useState } from 'react';
import { expect, fn, userEvent } from 'storybook/test';
import {
    noir,
    preview,
    reducedMotion,
    reducedTransparency,
    States,
    stage,
} from '../../../story-kit/story-kit';
import { RadarPad, type RadarPadStat } from './RadarPad';

const sheet: RadarPadStat[] = [
    { id: 'speed', label: 'Speed', value: 80 },
    { id: 'power', label: 'Power', value: 45 },
    { id: 'armour', label: 'Armour', value: 20 },
    { id: 'stamina', label: 'Stamina', value: 60 },
    { id: 'handling', label: 'Handling', value: 10 },
    { id: 'luck', label: 'Luck', value: 35 },
];

const level = (value: number) => sheet.map((stat) => ({ ...stat, value }));

const meta = {
    title: 'Controls/RadarPad',
    component: RadarPad,
    decorators: [stage],
    args: {
        label: 'Racer stats',
        stats: sheet,
        floor: 30,
        first: 'speed',
        second: 'stamina',
        firstLabel: 'best',
        secondLabel: 'next',
        onChange: fn(),
    },
} satisfies Meta<typeof RadarPad>;

export default meta;

type Story = StoryObj<typeof meta>;

const ranked = (stats: ReadonlyArray<RadarPadStat>) =>
    stats.filter((stat) => stat.value > 0).sort((a, b) => b.value - a.value);

export const Default: Story = {
    render: (args) => {
        const [stats, setStats] = useState(args.stats);
        const [best, next] = ranked([...stats]);
        return (
            <RadarPad
                {...args}
                stats={stats}
                first={best?.id ?? null}
                second={next?.id ?? null}
                onChange={(id, value) => {
                    args.onChange?.(id, value);
                    setStats((now) =>
                        now.map((stat) =>
                            stat.id === id ? { ...stat, value } : stat,
                        ),
                    );
                }}
            />
        );
    },
};

export const KeyboardSetsAndMoves: Story = {
    ...Default,
    play: async ({ args, canvas }) => {
        const power = canvas.getByRole('slider', { name: 'Power' });
        power.focus();
        await userEvent.keyboard('{ArrowUp}');
        await expect(args.onChange).toHaveBeenLastCalledWith('power', 50);
        await expect(power).toHaveAttribute('aria-valuenow', '50');
        await userEvent.keyboard('{PageDown}');
        await expect(power).toHaveAttribute('aria-valuenow', '40');
        await userEvent.keyboard('{Home}');
        await expect(
            canvas.getByRole('slider', { name: 'Power (best)' }),
        ).toHaveAttribute('aria-valuenow', '100');
        await expect(
            canvas.getByRole('slider', { name: 'Speed (next)' }),
        ).toBeVisible();
        await userEvent.keyboard('{End}');
        await expect(
            canvas.getByRole('slider', { name: 'Power' }),
        ).toHaveAttribute('aria-valuenow', '0');
        await userEvent.keyboard('{ArrowDown}');
        await expect(
            canvas.getByRole('slider', { name: 'Power' }),
        ).toHaveAttribute('aria-valuenow', '0');
        await userEvent.keyboard('{ArrowRight}');
        await expect(
            canvas.getByRole('slider', { name: 'Armour' }),
        ).toHaveFocus();
        await userEvent.keyboard('{ArrowLeft}{ArrowLeft}');
        await expect(
            canvas.getByRole('slider', { name: 'Speed (best)' }),
        ).toHaveFocus();
        await userEvent.keyboard('{ArrowLeft}');
        await expect(
            canvas.getByRole('slider', { name: 'Luck' }),
        ).toHaveFocus();
    },
};

export const OneTabStop: Story = {
    play: async ({ canvas }) => {
        const stops = canvas
            .getAllByRole('slider')
            .filter((slider) => slider.tabIndex === 0);
        await expect(stops).toHaveLength(1);
        await expect(stops[0]).toHaveAccessibleName('Speed (best)');
    },
};

export const WithMarks: Story = {
    args: {
        marks: [
            { id: 'a', stat: 'speed', value: 70, label: 'Noor' },
            { id: 'b', stat: 'speed', value: 70, label: 'Jo' },
            { id: 'c', stat: 'armour', value: 90, label: 'Sam' },
            { id: 'd', stat: 'luck', value: 35, label: 'Rik' },
        ],
    },
    play: async ({ canvas }) => {
        await expect(
            canvas.getByRole('img', { name: 'Noor, Jo' }),
        ).toHaveTextContent('2');
        await expect(canvas.getByRole('img', { name: 'Sam' })).toBeVisible();
        await expect(canvas.getByRole('img', { name: 'Rik' })).toBeVisible();
    },
};

export const WithOutline: Story = {
    args: {
        stats: level(0),
        first: null,
        second: null,
        outline: { speed: 70, stamina: 45, luck: 15 },
    },
};

export const NothingSet: Story = {
    args: { stats: level(0), first: null, second: null },
};

export const Everything: Story = {
    args: { stats: level(100), first: 'speed', second: 'power' },
};

export const NoFloor: Story = { args: { floor: undefined } };

export const FourSpokes: Story = {
    args: { stats: sheet.slice(0, 4), second: 'power' },
};

export const LongLabels: Story = {
    args: {
        stats: [
            { id: 'a', label: 'Seamanship', value: 40 },
            { id: 'b', label: 'Navigation', value: 100 },
            { id: 'c', label: 'Carpentry', value: 100 },
            { id: 'd', label: 'Signalling', value: 20 },
            { id: 'e', label: 'Gunnery', value: 100 },
            { id: 'f', label: 'Narrowboats', value: 100 },
        ],
        first: 'b',
        second: 'f',
    },
};

export const Disabled: Story = {
    args: { disabled: true },
    play: async ({ args, canvas }) => {
        const speed = canvas.getByRole('slider', { name: 'Speed (best)' });
        await expect(speed).toBeDisabled();
        await expect(args.onChange).not.toHaveBeenCalled();
    },
};

export const States_: Story = {
    name: 'States',
    render: (args) => (
        <States
            layout="tiles"
            items={[
                ['default', <RadarPad key="d" {...args} />],
                [
                    'hover',
                    <RadarPad
                        key="h"
                        {...args}
                        className="ui-story-hover-target"
                    />,
                ],
                [
                    'focus',
                    <RadarPad
                        key="f"
                        {...args}
                        className="ui-story-focus-target"
                    />,
                ],
                [
                    'active',
                    <RadarPad
                        key="a"
                        {...args}
                        className="ui-story-active-target"
                    />,
                ],
                ['disabled', <RadarPad key="x" {...args} disabled />],
                [
                    'nothing set',
                    <RadarPad
                        key="z"
                        {...args}
                        stats={level(0)}
                        first={null}
                        second={null}
                    />,
                ],
                [
                    'everything',
                    <RadarPad
                        key="m"
                        {...args}
                        stats={level(100)}
                        second="power"
                    />,
                ],
            ]}
        />
    ),
    play: async (context) => {
        await preview(
            '.ui-story-hover-target [data-stat="power"]',
            'hover',
        )(context);
        await preview(
            '.ui-story-focus-target [data-stat="power"]',
            'focus',
        )(context);
        await preview(
            '.ui-story-active-target [data-stat="power"]',
            'active',
        )(context);
    },
};

export const Noir: Story = { ...noir };
export const NoirDisabled: Story = { ...noir, args: { disabled: true } };
export const NoirWithOutline: Story = {
    ...noir,
    args: WithOutline.args,
};
export const ReducedMotion: Story = { ...reducedMotion };
export const ReducedTransparency: Story = { ...reducedTransparency };
