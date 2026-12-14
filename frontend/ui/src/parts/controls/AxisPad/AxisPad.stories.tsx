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
import { AxisPad, type AxisPadPoint } from './AxisPad';

const stick: AxisPadPoint[] = [
    { id: 'north-east', label: 'Fire', x: 1, y: 1 },
    { id: 'north-west', label: 'Jump', x: -1, y: 1 },
    { id: 'south-east', label: 'Duck', x: 1, y: -1 },
    { id: 'south-west', label: 'Run', x: -1, y: -1 },
    { id: 'centre', label: 'Rest', x: 0, y: 0 },
    { id: 'throttle', label: 'Boost', z: 1 },
];

const meta = {
    title: 'Controls/AxisPad',
    component: AxisPad,
    decorators: [stage],
    args: {
        label: 'Stick test',
        xAxis: { low: 'Left', high: 'Right' },
        yAxis: { low: 'Back', high: 'Forward' },
        zAxis: { low: 'Idle', high: 'Full' },
        points: stick,
        first: 'north-east',
        second: 'south-west',
        marker: { x: 0.2, y: 0.2, z: 0 },
        onPick: fn(),
    },
} satisfies Meta<typeof AxisPad>;

export default meta;

type Story = StoryObj<typeof meta>;

export const Default: Story = {};

export const WithPeers: Story = {
    args: {
        peers: [
            { id: 'a', label: 'Noor', x: -1, y: 1, z: 0 },
            { id: 'b', label: 'Jo', x: -1, y: 1, z: 1 },
            { id: 'c', label: 'Sam', x: 1, y: 1, z: 0 },
            { id: 'd', label: 'Rik', x: 0.3, y: -0.5 },
        ],
    },
    play: async ({ canvas }) => {
        await expect(
            canvas.getByRole('img', { name: 'Noor, Jo' }),
        ).toBeVisible();
        await expect(
            canvas.getByRole('img', { name: 'Noor, Sam' }),
        ).toBeVisible();
        canvas.getByRole('button', { name: 'Fire (first)' }).focus();
        await userEvent.keyboard('{ArrowRight}');
        await expect(
            canvas.getByRole('button', { name: 'Jump' }),
        ).toHaveFocus();
    },
};

export const Interactive: Story = {
    render: (args) => {
        const [first, setFirst] = useState<string | null>(null);
        const [second, setSecond] = useState<string | null>(null);
        const pick = (id: string) => {
            args.onPick?.(id);
            if (id === second) return setSecond(null);
            if (id === first) {
                setFirst(second);
                return setSecond(null);
            }
            if (first === null) return setFirst(id);
            setSecond(id);
        };
        const at = (id: string | null) =>
            args.points.find((point) => point.id === id);
        const a = at(first);
        const b = at(second) ?? a;
        const marker = a
            ? {
                  x: ((a.x ?? 0) + (b?.x ?? 0)) / 2,
                  y: ((a.y ?? 0) + (b?.y ?? 0)) / 2,
                  z: ((a.z ?? 0) + (b?.z ?? 0)) / 2,
              }
            : null;
        return (
            <AxisPad
                {...args}
                first={first}
                second={second}
                marker={marker}
                onPick={pick}
            />
        );
    },
    play: async ({ args, canvas }) => {
        const fire = canvas.getByRole('button', { name: 'Fire' });
        await userEvent.click(fire);
        await expect(args.onPick).toHaveBeenCalledWith('north-east');
        await expect(
            canvas.getByRole('button', { name: 'Fire (first)' }),
        ).toHaveAttribute('aria-pressed', 'true');

        await userEvent.click(canvas.getByRole('button', { name: 'Boost' }));
        await expect(
            canvas.getByRole('button', { name: 'Boost (second)' }),
        ).toHaveAttribute('aria-pressed', 'true');

        await userEvent.click(
            canvas.getByRole('button', { name: 'Fire (first)' }),
        );
        await expect(
            canvas.getByRole('button', { name: 'Boost (first)' }),
        ).toBeVisible();
        await expect(
            canvas.getByRole('button', { name: 'Fire' }),
        ).toHaveAttribute('aria-pressed', 'false');
    },
};

export const KeyboardMovesBetweenPoints: Story = {
    args: { first: null, second: null, marker: null },
    play: async ({ args, canvas }) => {
        canvas.getByRole('button', { name: 'Fire' }).focus();
        await userEvent.keyboard('{ArrowRight}');
        await expect(
            canvas.getByRole('button', { name: 'Jump' }),
        ).toHaveFocus();
        await userEvent.keyboard('{End}');
        await expect(
            canvas.getByRole('button', { name: 'Boost' }),
        ).toHaveFocus();
        await userEvent.keyboard('{Enter}');
        await expect(args.onPick).toHaveBeenCalledWith('throttle');
    },
};

export const NothingPicked: Story = {
    args: { first: null, second: null, marker: null },
};

export const FirstOnly: Story = {
    args: { second: null, marker: { x: 1, y: 1, z: 0 } },
};

export const LinkedToTheRail: Story = {
    args: {
        first: 'throttle',
        second: 'north-west',
        marker: { x: -0.4, y: 0.4, z: 0.6 },
    },
};

export const LowOnTheRail: Story = {
    args: {
        first: 'south-east',
        second: null,
        marker: { x: 1, y: -1, z: -0.6 },
    },
};

export const TwoAxesOnly: Story = {
    args: { zAxis: undefined, marker: { x: 0.2, y: 0.2 } },
};

export const Disabled: Story = { args: { disabled: true } };

export const States_: Story = {
    name: 'States',
    render: (args) => (
        <States
            layout="tiles"
            items={[
                ['default', <AxisPad key="d" {...args} />],
                [
                    'hover',
                    <AxisPad
                        key="h"
                        {...args}
                        className="ui-story-hover-target"
                    />,
                ],
                [
                    'focus',
                    <AxisPad
                        key="f"
                        {...args}
                        className="ui-story-focus-target"
                    />,
                ],
                ['disabled', <AxisPad key="x" {...args} disabled />],
            ]}
        />
    ),
    play: async (context) => {
        await preview(
            '.ui-story-hover-target [data-point="centre"]',
            'hover',
        )(context);
        await preview(
            '.ui-story-focus-target [data-point="centre"]',
            'focus',
        )(context);
    },
};

export const Noir: Story = { ...noir };
export const NoirDisabled: Story = { ...noir, args: { disabled: true } };
export const ReducedMotion: Story = { ...reducedMotion };
export const ReducedTransparency: Story = { ...reducedTransparency };
