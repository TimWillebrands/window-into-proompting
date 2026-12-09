import type { Meta, StoryObj } from '@storybook/react-vite';
import { useReducer, useState } from 'react';
import { expect, userEvent, waitFor, within } from 'storybook/test';
import {
    Desk,
    noir,
    reducedMotion,
    reducedTransparency,
} from '../../../story-kit/story-kit';
import { Presence } from '../../controls/Presence/Presence';
import { Text } from '../../controls/Text/Text';
import { TextArea } from '../../controls/TextArea/TextArea';
import { Icon, type IconName } from '../../icons';
import { Expander } from '../../surfaces/Expander/Expander';
import { Pane } from '../../surfaces/Pane/Pane';
import { WindowLayout } from '../../surfaces/WindowLayout/WindowLayout';
import { ContactRow } from '../../views/ContactRow/ContactRow';
import { DesktopIcon } from '../DesktopIcon/DesktopIcon';
import {
    StartMenu,
    StartMenuAction,
    StartMenuItem,
} from '../StartMenu/StartMenu';
import { Tray, TrayButton } from '../Tray/Tray';
import {
    emptyDesktop,
    placeOf,
    type WindowAction,
    type WindowManagerState,
    windowActions,
    windowReducer,
} from '../WindowManager/WindowManager';
import { Desktop, launchProgram, type Program } from './Desktop';

const programs: (Program & { icon: IconName })[] = [
    {
        id: 'notepad',
        title: 'Untitled - Notepad',
        icon: 'notepad',
        defaultBounds: { x: 72, y: 40, width: 420, height: 280 },
        render: () => (
            <TextArea
                aria-label="Text"
                className="ui-story-fill"
                defaultValue="Drag me by the title bar, resize me from any edge, push me against an edge of the screen or of a window to dock, or pause over the middle of another window to make tabs."
            />
        ),
    },
    {
        id: 'computer',
        title: 'My Computer',
        icon: 'computer',
        defaultBounds: { x: 360, y: 120, width: 380, height: 260 },
        render: () => (
            <div className="ui-story-body">
                <Text as="p">
                    Every window is a program. The desktop places it, stacks it,
                    minimises it to the taskbar and remembers where it was.
                </Text>
            </div>
        ),
    },
    {
        id: 'calculator',
        title: 'Calculator',
        icon: 'calculator',
        singleton: false,
        defaultBounds: { width: 260, height: 220 },
        minSize: { width: 200, height: 160 },
        render: (_props, window) => (
            <div className="ui-story-body">
                <Text as="p">{window.id}</Text>
            </div>
        ),
    },
];

const messenger: Program & { icon: IconName } = {
    id: 'messenger',
    title: 'Messenger',
    icon: 'messenger',
    skin: 'msn',
    defaultBounds: { x: 880, y: 40, width: 300, height: 480 },
    render: () => (
        <WindowLayout scroll="none" contentLabel="Contacts">
            <Pane surface="sunken" pad="xs">
                <Expander title="Online" count={2}>
                    {['Ada', 'Linus'].map((name) => (
                        <ContactRow
                            key={name}
                            name={name}
                            picture={<Presence shape="buddy" status="online" />}
                        />
                    ))}
                </Expander>
            </Pane>
        </WindowLayout>
    ),
};

const withMessenger = [...programs, messenger];

const programOf = (id: string) => {
    const program = withMessenger.find((entry) => entry.id === id);
    if (!program) throw new Error(id);
    return program;
};

const area = { width: 1280, height: 770 };

const seeded = (...actions: WindowAction[]) =>
    actions.reduce(windowReducer, emptyDesktop);

const then = (
    state: WindowManagerState,
    ...steps: ((state: WindowManagerState) => WindowAction)[]
) =>
    steps.reduce(
        (current, step) => windowReducer(current, step(current)),
        state,
    );

const leafOf = (state: WindowManagerState, id: string) => {
    const place = placeOf(state, id);
    if (place?.kind !== 'dock') throw new Error(`${id} is not docked`);
    return place.leaf.id;
};

const dockedSideBySide = seeded(
    launchProgram(programOf('notepad'), { area }),
    launchProgram(programOf('computer'), { area }),
    windowActions.dock('notepad', 'left'),
    windowActions.dock('computer', 'right'),
);

const calculators = (count: number) =>
    Array.from({ length: count }, (_, i) =>
        launchProgram(programOf('calculator'), { id: `calc-${i + 1}`, area }),
    );

const trellis = then(
    seeded(
        launchProgram(programOf('notepad'), { area }),
        launchProgram(programOf('computer'), { area }),
        ...calculators(4),
        windowActions.dock('notepad', 'left'),
        windowActions.dock('computer', 'right'),
    ),
    (state) =>
        windowActions.dock('calc-1', 'bottom', {
            target: leafOf(state, 'computer'),
        }),
    (state) =>
        windowActions.dock('calc-2', 'right', {
            target: leafOf(state, 'calc-1'),
        }),
    (state) =>
        windowActions.dock('calc-3', 'bottom', {
            target: leafOf(state, 'calc-2'),
        }),
    (state) =>
        windowActions.dock('calc-4', 'right', {
            target: leafOf(state, 'calc-3'),
        }),
);

const twoWindows = seeded(
    launchProgram(programOf('notepad'), { area }),
    launchProgram(programOf('computer'), { area }),
    windowActions.move('computer', { x: 540, y: 140 }, area),
);

function Demo({
    initial = twoWindows,
    skinned = false,
}: {
    initial?: WindowManagerState;
    skinned?: boolean;
}) {
    const [state, dispatch] = useReducer(windowReducer, initial);
    const [byName, setByName] = useState(false);
    const installed = skinned ? withMessenger : programs;
    const shown = byName
        ? [...installed].sort((a, b) => a.title.localeCompare(b.title))
        : installed;
    const launch = (id: string) => dispatch(launchProgram(programOf(id)));
    const closeStart = () => dispatch(windowActions.startMenu(false));
    return (
        <Desktop
            className="ui-story-fill"
            state={state}
            onAction={dispatch}
            programs={installed}
            minSize={{ width: 240, height: 160 }}
            desktopMenu={[
                {
                    id: 'arrange',
                    label: 'Arrange Icons By',
                    items: [
                        {
                            id: 'name',
                            label: 'Name',
                            checked: byName,
                            onSelect: () => setByName(true),
                        },
                    ],
                },
                { id: 'refresh', label: 'Refresh', onSelect: () => {} },
                { type: 'separator', id: 'properties-separator' },
                {
                    id: 'properties',
                    label: 'Properties',
                    onSelect: () => launch('computer'),
                },
            ]}
            icons={shown.map((program) => (
                <DesktopIcon
                    key={program.id}
                    icon={<Icon name={program.icon} size={48} />}
                    label={program.title}
                    onClick={() => launch(program.id)}
                />
            ))}
            startMenu={
                <StartMenu
                    user="Visitor"
                    picture={<Icon name="user" size={32} />}
                    onClose={closeStart}
                    programs={installed.map((program) => (
                        <StartMenuItem
                            key={program.id}
                            icon={<Icon name={program.icon} size={32} />}
                            label={program.title}
                            onClick={() => {
                                closeStart();
                                launch(program.id);
                            }}
                        />
                    ))}
                    footer={
                        <StartMenuAction tone="caution" onClick={closeStart}>
                            Log Off
                        </StartMenuAction>
                    }
                />
            }
            tray={
                <Tray clock="21:04">
                    <TrayButton
                        icon={<Icon name="bell" />}
                        label="Notifications"
                    />
                </Tray>
            }
        />
    );
}

const meta = {
    title: 'Chrome/Desktop',
    component: Demo,
    parameters: { layout: 'fullscreen' },
    decorators: [
        (Story, context) => (
            <Desk size="full">
                <Story key={context.id} />
            </Desk>
        ),
    ],
    beforeEach: () => {
        if (!navigator.webdriver) return;
        const original = document.startViewTransition;
        Object.defineProperty(document, 'startViewTransition', {
            value: undefined,
            configurable: true,
        });
        return () => {
            Object.defineProperty(document, 'startViewTransition', {
                value: original,
                configurable: true,
            });
        };
    },
} satisfies Meta<typeof Demo>;

export default meta;

type Story = StoryObj<typeof meta>;

const frameOf = (canvas: HTMLElement, title: string) => {
    const window = within(canvas).getByRole('region', { name: title });
    const frame = window.parentElement;
    if (!frame) throw new Error(title);
    return { window, frame };
};

const pointer = (
    type: string,
    target: Element,
    clientX: number,
    clientY: number,
) =>
    target.dispatchEvent(
        new PointerEvent(type, {
            bubbles: true,
            cancelable: true,
            composed: true,
            pointerId: 1,
            pointerType: 'mouse',
            isPrimary: true,
            button: 0,
            buttons: type === 'pointerup' ? 0 : 1,
            clientX,
            clientY,
        }),
    );

const shownAnimation = (animation: Animation) => {
    const target =
        animation.effect instanceof KeyframeEffect
            ? animation.effect.target
            : null;
    return !target?.closest('[data-hidden], [data-minimised]');
};

const settle = () =>
    Promise.all(
        document
            .getAnimations()
            .filter(shownAnimation)
            .map((animation) => animation.finished),
    );

const nextFrame = () =>
    new Promise((resolve) => requestAnimationFrame(() => resolve(null)));

async function drag(
    target: Element,
    from: { x: number; y: number },
    to: { x: number; y: number },
) {
    pointer('pointerdown', target, from.x, from.y);
    const steps = 6;
    for (let step = 1; step <= steps; step++) {
        pointer(
            'pointermove',
            target,
            from.x + ((to.x - from.x) * step) / steps,
            from.y + ((to.y - from.y) * step) / steps,
        );
        await nextFrame();
    }
    pointer('pointerup', target, to.x, to.y);
    await nextFrame();
}

const titleBarOf = (window: HTMLElement) => {
    const bar = window.querySelector('.ui-window-titlebar');
    if (!bar) throw new Error('no title bar');
    const box = bar.getBoundingClientRect();
    return { bar, x: box.left + 60, y: box.top + box.height / 2 };
};

export const Default: Story = {};

export const Empty: Story = { args: { initial: emptyDesktop } };

export const Maximised: Story = {
    args: {
        initial: seeded(
            launchProgram(programOf('notepad'), { area }),
            windowActions.maximise('notepad'),
        ),
    },
};

export const DockedSideBySide: Story = {
    args: { initial: dockedSideBySide },
};

export const NestedTrellis: Story = {
    args: { initial: trellis },
};

export const ZoomedIntoASpace: Story = {
    args: {
        initial: windowReducer(
            trellis,
            windowActions.zoom(leafOf(trellis, 'calc-2')),
        ),
    },
};

export const TabGroup: Story = {
    args: {
        initial: seeded(
            launchProgram(programOf('notepad'), { area }),
            launchProgram(programOf('computer'), { area }),
            windowActions.tab('computer', 'notepad'),
            launchProgram(programOf('calculator'), { id: 'calc-1', area }),
            windowActions.dock('calc-1', 'right'),
            launchProgram(programOf('calculator'), { id: 'calc-2', area }),
            windowActions.tab('calc-2', 'calc-1'),
        ),
    },
};

export const OpensFocusesAndCascades: Story = {
    args: { initial: emptyDesktop },
    play: async ({ canvasElement }) => {
        const canvas = within(canvasElement);
        await userEvent.click(
            canvas.getByRole('button', { name: 'Calculator' }),
        );
        await userEvent.click(
            canvas.getAllByRole('button', {
                name: 'Calculator',
            })[0] as HTMLElement,
        );
        const tasks = within(
            canvas.getByRole('toolbar', { name: 'Open windows' }),
        );
        await waitFor(() =>
            expect(
                tasks.getAllByRole('button', { name: 'Calculator' }),
            ).toHaveLength(2),
        );
        const [first, second] = canvas.getAllByRole('region', {
            name: 'Calculator',
        });
        if (!first || !second) throw new Error('two calculators');
        await expect(first.parentElement?.style.transform).toBe(
            'translate(48px, 24px)',
        );
        await expect(second.parentElement?.style.transform).toBe(
            'translate(72px, 48px)',
        );
        const a = first.getBoundingClientRect();
        await expect(second).not.toHaveAttribute('data-inactive');
        await expect(first).toHaveAttribute('data-inactive');
        pointer('pointerdown', first, a.left + 20, a.top + 60);
        pointer('pointerup', first, a.left + 20, a.top + 60);
        await waitFor(() => expect(first).not.toHaveAttribute('data-inactive'));
        await expect(second).toHaveAttribute('data-inactive');
    },
};

export const KeepsStateWhenMinimised: Story = {
    play: async ({ canvasElement }) => {
        await settle();
        const canvas = within(canvasElement);
        const { window, frame } = frameOf(canvasElement, 'Untitled - Notepad');
        const text = within(window).getByRole('textbox', { name: 'Text' });
        await userEvent.clear(text);
        await userEvent.type(text, 'Still here');
        await userEvent.click(
            within(window).getByRole('button', { name: 'Minimise' }),
        );
        await waitFor(() => expect(frame).toHaveAttribute('data-minimised'));
        await expect(frame).toHaveAttribute('inert');
        await expect(window).not.toBeVisible();
        await expect(text).not.toHaveFocus();
        const task = within(
            canvas.getByRole('toolbar', { name: 'Open windows' }),
        ).getByRole('button', { name: 'Untitled - Notepad' });
        await userEvent.click(task);
        await waitFor(() =>
            expect(frame).not.toHaveAttribute('data-minimised'),
        );
        await expect(window).toBeVisible();
        await expect(window.isConnected).toBe(true);
        await expect(text).toHaveValue('Still here');
        await expect(
            window
                .getAnimations()
                .filter((animation) => animation instanceof CSSAnimation),
        ).toHaveLength(0);
    },
};

export const SkinnedProgram: Story = {
    args: {
        skinned: true,
        initial: seeded(
            launchProgram(programOf('notepad'), { area }),
            launchProgram(messenger, { area }),
        ),
    },
    play: async ({ canvasElement }) => {
        const { window } = frameOf(canvasElement, 'Messenger');
        await expect(window).toHaveAttribute('data-ui-skin', 'msn');
        await expect(window).toHaveAttribute('data-title-bar', 'tall');
        const task = within(
            within(canvasElement).getByRole('toolbar', {
                name: 'Open windows',
            }),
        ).getByRole('button', { name: 'Messenger' });
        await expect(task.closest('[data-ui-skin]')).toBeNull();
    },
};

export const MinimiseAndRestore: Story = {
    play: async ({ canvasElement }) => {
        const canvas = within(canvasElement);
        const { window } = frameOf(canvasElement, 'My Computer');
        await userEvent.click(
            within(window).getByRole('button', { name: 'Minimise' }),
        );
        await waitFor(() =>
            expect(
                canvas.queryByRole('region', { name: 'My Computer' }),
            ).not.toBeInTheDocument(),
        );
        const tasks = within(
            canvas.getByRole('toolbar', { name: 'Open windows' }),
        );
        const task = tasks.getByRole('button', { name: 'My Computer' });
        await expect(task).toHaveAttribute('aria-pressed', 'false');
        await expect(
            tasks.getByRole('button', { name: 'Untitled - Notepad' }),
        ).toHaveAttribute('aria-pressed', 'true');
        await userEvent.click(task);
        await waitFor(() =>
            expect(task).toHaveAttribute('aria-pressed', 'true'),
        );
        await expect(
            canvas.getByRole('region', { name: 'My Computer' }),
        ).toBeInTheDocument();
        await userEvent.click(task);
        await waitFor(() =>
            expect(
                canvas.queryByRole('region', { name: 'My Computer' }),
            ).not.toBeInTheDocument(),
        );
    },
};

export const MaximiseByDoubleClick: Story = {
    args: { initial: seeded(launchProgram(programOf('computer'), { area })) },
    play: async ({ canvasElement }) => {
        const { window } = frameOf(canvasElement, 'My Computer');
        const { bar } = titleBarOf(window);
        await userEvent.dblClick(bar);
        await waitFor(() => expect(window).toHaveAttribute('data-maximised'));
        await userEvent.click(
            within(window).getByRole('button', { name: 'Restore' }),
        );
        await waitFor(() =>
            expect(window).not.toHaveAttribute('data-maximised'),
        );
    },
};

export const DragsByTheTitleBar: Story = {
    play: async ({ canvasElement }) => {
        await settle();
        const { window, frame } = frameOf(canvasElement, 'My Computer');
        const before = window.getBoundingClientRect();
        const { bar, x, y } = titleBarOf(window);
        await drag(bar, { x, y }, { x: x + 120, y: y + 80 });
        await waitFor(() => {
            const after = window.getBoundingClientRect();
            expect(Math.round(after.left - before.left)).toBe(120);
            expect(Math.round(after.top - before.top)).toBe(80);
        });
        await expect(frame.style.transform).toBe(
            `translate(${Math.round(before.left + 120)}px, ${Math.round(before.top + 80)}px)`,
        );
    },
};

export const ResizesByTheCorner: Story = {
    play: async ({ canvasElement }) => {
        await settle();
        const { window, frame } = frameOf(canvasElement, 'My Computer');
        const before = window.getBoundingClientRect();
        const grip = frame.querySelector('[data-grip="se"]');
        if (!grip) throw new Error('no grip');
        const box = grip.getBoundingClientRect();
        const from = {
            x: box.left + box.width / 2,
            y: box.top + box.height / 2,
        };
        await drag(grip, from, { x: from.x + 100, y: from.y + 60 });
        await waitFor(() => {
            const after = window.getBoundingClientRect();
            expect(Math.round(after.width - before.width)).toBe(100);
            expect(Math.round(after.height - before.height)).toBe(60);
        });
        await drag(
            grip,
            { x: from.x + 100, y: from.y + 60 },
            { x: from.x - 900, y: from.y - 900 },
        );
        await waitFor(() => {
            const after = window.getBoundingClientRect();
            expect(Math.round(after.width)).toBe(240);
            expect(Math.round(after.height)).toBe(160);
        });
    },
};

const areaOf = (canvas: HTMLElement) => {
    const desk = canvas
        .querySelector('.ui-desktop-area')
        ?.getBoundingClientRect();
    if (!desk) throw new Error('no desktop');
    return desk;
};

const gapOf = (canvas: HTMLElement) => {
    const element = canvas.querySelector('.ui-desktop-area');
    if (!element) throw new Error('no desktop');
    return Number.parseFloat(
        getComputedStyle(element).getPropertyValue('--ui-dock-gap'),
    );
};

const wait = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));

export const DocksToTheEdges: Story = {
    play: async ({ canvasElement }) => {
        await settle();
        const { window } = frameOf(canvasElement, 'My Computer');
        const desk = areaOf(canvasElement);
        const gap = gapOf(canvasElement);
        const start = titleBarOf(window);
        await drag(start.bar, start, { x: desk.left + 1, y: start.y + 40 });
        await waitFor(() => {
            const box = window.getBoundingClientRect();
            expect(Math.round(box.left)).toBe(Math.round(desk.left));
            expect(Math.round(box.width)).toBe(
                Math.round(desk.width / 2 - gap / 2),
            );
            expect(Math.round(box.height)).toBe(Math.round(desk.height));
        });
        await expect(window.parentElement).toHaveAttribute('data-docked');
        const docked = titleBarOf(window);
        await drag(docked.bar, docked, {
            x: desk.left + desk.width * 0.75,
            y: desk.top + desk.height / 2,
        });
        await waitFor(() =>
            expect(Math.round(window.getBoundingClientRect().width)).toBe(380),
        );
        await expect(window.parentElement).not.toHaveAttribute('data-docked');
        const away = titleBarOf(window);
        await drag(away.bar, away, { x: away.x, y: desk.top + 1 });
        await waitFor(() => {
            const box = window.getBoundingClientRect();
            expect(Math.round(box.top)).toBe(Math.round(desk.top));
            expect(Math.round(box.width)).toBe(Math.round(desk.width));
            expect(Math.round(box.height)).toBe(
                Math.round(desk.height / 2 - gap / 2),
            );
        });
        await settle();
    },
};

export const DocksOnTheEdgeOfAWindow: Story = {
    args: { initial: dockedSideBySide },
    play: async ({ canvasElement }) => {
        await settle();
        const canvas = within(canvasElement);
        await userEvent.click(
            canvas.getByRole('button', { name: 'Calculator' }),
        );
        const calculator = await canvas.findByRole('region', {
            name: 'Calculator',
        });
        const notepad = frameOf(canvasElement, 'Untitled - Notepad').window;
        const target = notepad.getBoundingClientRect();
        const start = titleBarOf(calculator);
        await drag(start.bar, start, {
            x: target.left + target.width / 2,
            y: target.bottom - 10,
        });
        await waitFor(() => {
            const box = calculator.getBoundingClientRect();
            const above = notepad.getBoundingClientRect();
            expect(Math.round(box.left)).toBe(Math.round(above.left));
            expect(Math.round(box.width)).toBe(Math.round(above.width));
            expect(box.top).toBeGreaterThan(above.bottom - 1);
        });
        await settle();
    },
};

export const PausingOverAWindowMakesTabs: Story = {
    play: async ({ canvasElement }) => {
        await settle();
        const notepad = frameOf(canvasElement, 'Untitled - Notepad').window;
        const computer = frameOf(canvasElement, 'My Computer').window;
        const target = computer.getBoundingClientRect();
        const start = titleBarOf(notepad);
        const centre = {
            x: target.left + target.width / 2,
            y: target.top + target.height / 2,
        };
        pointer('pointerdown', start.bar, start.x, start.y);
        for (let step = 1; step <= 6; step++) {
            pointer(
                'pointermove',
                start.bar,
                start.x + ((centre.x - start.x) * step) / 6,
                start.y + ((centre.y - start.y) * step) / 6,
            );
            await nextFrame();
        }
        await wait(600);
        pointer('pointermove', start.bar, centre.x + 1, centre.y);
        await nextFrame();
        const preview = canvasElement.querySelector('.ui-desktop-drop');
        await expect(preview).toHaveAttribute('data-zone', 'tab');
        pointer('pointerup', start.bar, centre.x + 1, centre.y);
        const tabs = await within(canvasElement).findByRole('tablist', {
            name: 'Tabs',
        });
        const [first, second] = within(tabs).getAllByRole('tab');
        await expect(first).toHaveAccessibleName('My Computer');
        await expect(second).toHaveAttribute('aria-selected', 'true');
        await expect(notepad).toBeVisible();
        await expect(computer).not.toBeVisible();
        if (!first) throw new Error('tab');
        await userEvent.click(first);
        await waitFor(() => expect(computer).toBeVisible());
        await expect(notepad).not.toBeVisible();
        await settle();
    },
};

export const ResizesTheSeam: Story = {
    args: { initial: dockedSideBySide },
    play: async ({ canvasElement }) => {
        await settle();
        const left = frameOf(canvasElement, 'Untitled - Notepad').window;
        const before = left.getBoundingClientRect().width;
        const seams = within(canvasElement).getAllByRole('separator', {
            name: 'Resize',
        });
        const seam = seams[0];
        if (!seam) throw new Error('no seam');
        const box = seam.getBoundingClientRect();
        const from = {
            x: box.left + box.width / 2,
            y: box.top + box.height / 2,
        };
        await drag(seam, from, { x: from.x + 100, y: from.y });
        await waitFor(() =>
            expect(
                Math.round(left.getBoundingClientRect().width - before),
            ).toBe(100),
        );
        seam.focus();
        const value = Number(seam.getAttribute('aria-valuenow'));
        await userEvent.keyboard('{ArrowRight}');
        await waitFor(() =>
            expect(Number(seam.getAttribute('aria-valuenow'))).toBeGreaterThan(
                value,
            ),
        );
        await settle();
    },
};

export const TheCameraByKeyboard: Story = {
    args: { initial: trellis },
    play: async ({ canvasElement }) => {
        await settle();
        const canvas = within(canvasElement);
        const desk = areaOf(canvasElement);
        await expect(
            canvasElement.querySelectorAll('.ui-desktop-tile').length,
        ).toBeGreaterThan(0);
        const notepad = frameOf(canvasElement, 'Untitled - Notepad').window;
        await userEvent.click(within(notepad).getByRole('textbox'));
        await userEvent.keyboard('{Control>}{Alt>}{Enter}{/Alt}{/Control}');
        await waitFor(() => {
            const box = notepad.getBoundingClientRect();
            expect(Math.round(box.width)).toBe(Math.round(desk.width));
            expect(Math.round(box.height)).toBe(Math.round(desk.height));
        });
        await expect(notepad).toHaveAttribute('data-maximised');
        await userEvent.keyboard(
            '{Control>}{Alt>}{Shift>}1{/Shift}{/Alt}{/Control}',
        );
        const views = await canvas.findByRole('group', { name: 'Saved views' });
        await userEvent.keyboard('{Control>}{Alt>}[Space]{/Alt}{/Control}');
        await waitFor(() =>
            expect(
                Math.round(notepad.getBoundingClientRect().width),
            ).toBeLessThan(Math.round(desk.width / 2)),
        );
        await userEvent.keyboard(
            '{Control>}{Alt>}{ArrowRight}{/Alt}{/Control}',
        );
        await userEvent.click(
            within(views).getByRole('button', { name: 'View 1' }),
        );
        await waitFor(() =>
            expect(Math.round(notepad.getBoundingClientRect().width)).toBe(
                Math.round(desk.width),
            ),
        );
        await expect(
            within(views).getByRole('button', { name: 'View 1' }),
        ).toHaveAttribute('aria-pressed', 'true');
        await settle();
    },
};

export const TilesZoomIn: Story = {
    args: { initial: trellis },
    play: async ({ canvasElement }) => {
        await settle();
        const tile =
            canvasElement.querySelector<HTMLElement>('.ui-desktop-tile');
        if (!tile) throw new Error('no tile');
        await userEvent.dblClick(tile);
        await waitFor(() =>
            expect(canvasElement.querySelector('.ui-desktop-tile')).toBeNull(),
        );
        await settle();
    },
};

export const ZoomsByWheelAndRectangle: Story = {
    args: { initial: trellis },
    play: async ({ canvasElement }) => {
        await settle();
        const desk = areaOf(canvasElement);
        const area = canvasElement.querySelector('.ui-desktop-area');
        const notepad = frameOf(canvasElement, 'Untitled - Notepad').window;
        if (!area) throw new Error('no desktop');
        const box = notepad.getBoundingClientRect();
        area.dispatchEvent(
            new WheelEvent('wheel', {
                bubbles: true,
                cancelable: true,
                ctrlKey: true,
                altKey: true,
                deltaY: -120,
                clientX: box.left + box.width / 2,
                clientY: box.top + box.height / 2,
            }),
        );
        await waitFor(() =>
            expect(Math.round(notepad.getBoundingClientRect().width)).toBe(
                Math.round(desk.width),
            ),
        );
        await settle();
        area.dispatchEvent(
            new WheelEvent('wheel', {
                bubbles: true,
                cancelable: true,
                ctrlKey: true,
                altKey: true,
                deltaY: 120,
                clientX: desk.left + 100,
                clientY: desk.top + 100,
            }),
        );
        await waitFor(() =>
            expect(
                Math.round(notepad.getBoundingClientRect().width),
            ).toBeLessThan(Math.round(desk.width / 2)),
        );
        await settle();
        const tiles = Array.from(
            canvasElement.querySelectorAll<HTMLElement>('.ui-desktop-tile'),
        ).map((tile) => tile.getBoundingClientRect());
        const left = Math.min(...tiles.map((tile) => tile.left));
        const top = Math.min(...tiles.map((tile) => tile.top));
        const right = Math.max(...tiles.map((tile) => tile.right));
        const bottom = Math.max(...tiles.map((tile) => tile.bottom));
        const press = (type: string, x: number, y: number) =>
            area.dispatchEvent(
                new PointerEvent(type, {
                    bubbles: true,
                    cancelable: true,
                    pointerId: 1,
                    pointerType: 'mouse',
                    isPrimary: true,
                    button: 0,
                    buttons: type === 'pointerup' ? 0 : 1,
                    shiftKey: true,
                    ctrlKey: true,
                    clientX: x,
                    clientY: y,
                }),
            );
        press('pointerdown', left + 2, top + 2);
        await nextFrame();
        window.dispatchEvent(
            new PointerEvent('pointermove', {
                pointerId: 1,
                clientX: right - 2,
                clientY: bottom - 2,
            }),
        );
        await nextFrame();
        await expect(
            canvasElement.querySelector('.ui-desktop-lasso'),
        ).toBeInTheDocument();
        window.dispatchEvent(
            new PointerEvent('pointerup', {
                pointerId: 1,
                clientX: right - 2,
                clientY: bottom - 2,
            }),
        );
        await waitFor(() =>
            expect(canvasElement.querySelector('.ui-desktop-tile')).toBeNull(),
        );
        await expect(
            canvasElement.querySelector('.ui-desktop-lasso'),
        ).not.toBeInTheDocument();
        await settle();
    },
};

export const DocksFromTheWindowMenu: Story = {
    play: async ({ canvasElement }) => {
        await settle();
        const { window } = frameOf(canvasElement, 'My Computer');
        const desk = areaOf(canvasElement);
        const { bar } = titleBarOf(window);
        await userEvent.pointer({ keys: '[MouseRight]', target: bar });
        const page = within(canvasElement.ownerDocument.body);
        const menu = await page.findByRole('menu', { name: 'My Computer' });
        await userEvent.click(
            within(menu).getByRole('menuitem', { name: 'Dock' }),
        );
        await userEvent.click(
            await page.findByRole('menuitem', { name: 'Right' }),
        );
        await waitFor(() => {
            const box = window.getBoundingClientRect();
            expect(Math.round(box.right)).toBe(Math.round(desk.right));
            expect(Math.round(box.height)).toBe(Math.round(desk.height));
        });
        await expect(window.parentElement).toHaveAttribute('data-docked');
        await settle();
    },
};

export const KeyboardThroughTheTaskbar: Story = {
    play: async ({ canvasElement }) => {
        const canvas = within(canvasElement);
        const tasks = within(
            canvas.getByRole('toolbar', { name: 'Open windows' }),
        );
        const notepad = tasks.getByRole('button', {
            name: 'Untitled - Notepad',
        });
        notepad.focus();
        await userEvent.keyboard('{ArrowRight}');
        const computer = tasks.getByRole('button', { name: 'My Computer' });
        await expect(computer).toHaveFocus();
        await userEvent.keyboard('{ArrowLeft}{Enter}');
        const window = canvas.getByRole('region', {
            name: 'Untitled - Notepad',
        });
        await waitFor(() =>
            expect(window).not.toHaveAttribute('data-inactive'),
        );
        await waitFor(() => expect(window).toHaveFocus());
        await userEvent.keyboard('{Escape}');
        await expect(
            canvas.getByRole('region', { name: 'Untitled - Notepad' }),
        ).toBeInTheDocument();
    },
};

export const StartMenuOpens: Story = {
    play: async ({ canvasElement }) => {
        const canvas = within(canvasElement);
        await userEvent.click(canvas.getByRole('button', { name: 'start' }));
        const menu = await canvas.findByRole('menu', { name: 'Start menu' });
        await userEvent.click(
            within(menu).getByRole('menuitem', { name: 'Calculator' }),
        );
        await waitFor(() =>
            expect(
                canvas.queryByRole('menu', { name: 'Start menu' }),
            ).not.toBeInTheDocument(),
        );
        await expect(
            canvas.getByRole('region', { name: 'Calculator' }),
        ).toBeInTheDocument();
    },
};

export const DesktopMenu: Story = {
    play: async ({ canvasElement }) => {
        const area = canvasElement.querySelector('.ui-desktop-icons');
        if (!area) throw new Error('no desktop');
        const box = area.getBoundingClientRect();
        await userEvent.pointer({
            keys: '[MouseRight]',
            target: area,
            coords: { clientX: box.right - 200, clientY: box.bottom - 200 },
        });
        const page = within(canvasElement.ownerDocument.body);
        const menu = await page.findByRole('menu', { name: 'Desktop' });
        await expect(
            within(menu).getByRole('menuitem', { name: 'Refresh' }),
        ).toBeInTheDocument();
        await userEvent.click(
            within(menu).getByRole('menuitem', { name: 'Properties' }),
        );
        await waitFor(() =>
            expect(
                within(canvasElement).getByRole('region', {
                    name: 'My Computer',
                }),
            ).not.toHaveAttribute('data-inactive'),
        );
    },
};

export const Noir: Story = { ...noir };

export const ReducedMotion: Story = { ...reducedMotion };

export const ReducedTransparency: Story = {
    ...reducedTransparency,
    args: { initial: dockedSideBySide },
};

export const NoirTrellis: Story = { ...noir, args: { initial: trellis } };

export const NoirTabs: Story = {
    ...noir,
    args: { initial: TabGroup.args?.initial },
};
