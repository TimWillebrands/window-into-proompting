import { describe, expect, it } from 'vitest';
import {
    windowActions as act,
    cascadeStep,
    currentView,
    emptyDesktop,
    isVisible,
    placeOf,
    type WindowAction,
    type WindowManagerState,
    windowReducer,
} from './WindowManager';

const area = { width: 1000, height: 700 };

const run = (...actions: WindowAction[]) =>
    actions.reduce(windowReducer, emptyDesktop);

const notepad = act.open({
    appId: 'notepad',
    title: 'Notepad',
    icon: 'notepad',
    bounds: { x: 100, y: 80, width: 400, height: 300 },
    area,
});

const paint = act.open({
    appId: 'paint',
    title: 'Paint',
    icon: 'paint',
    bounds: { x: 600, y: 400, width: 300, height: 200 },
    area,
});

const at = (state: WindowManagerState, id: string) => {
    const window = state.windows[id];
    if (!window) throw new Error(`no window ${id}`);
    return window;
};

describe('open', () => {
    it('places the first window where its program asks, in front', () => {
        const state = run(notepad);
        expect(at(state, 'notepad')).toMatchObject({
            x: 100,
            y: 80,
            width: 400,
            height: 300,
            zIndex: 1,
            minimized: false,
            maximized: false,
            restoreBounds: null,
            props: {},
        });
        expect(state.focusedId).toBe('notepad');
        expect(state.order).toEqual(['notepad']);
        expect(state.zCounter).toBe(1);
    });

    it('cascades each new window down and right from the last', () => {
        const state = run(notepad, paint);
        expect(at(state, 'paint')).toMatchObject({
            x: 100 + cascadeStep,
            y: 80 + cascadeStep,
        });
        expect(state.focusedId).toBe('paint');
    });

    it('wraps the cascade inside the desktop', () => {
        const tall = act.open({
            appId: 'tall',
            title: 'Tall',
            icon: 'document',
            bounds: { width: 300, height: 650 },
            area,
        });
        const state = run(notepad, tall);
        expect(at(state, 'tall').y).toBe(cascadeStep);
        const wide = act.open({
            appId: 'wide',
            title: 'Wide',
            icon: 'document',
            bounds: { width: 900, height: 200 },
            area,
        });
        expect(at(run(notepad, wide), 'wide').x).toBe(cascadeStep);
    });

    it('shrinks a window to fit a small desktop', () => {
        const state = windowReducer(emptyDesktop, {
            ...notepad,
            area: { width: 320, height: 240 },
        } as WindowAction);
        expect(at(state, 'notepad')).toMatchObject({
            x: 0,
            y: 0,
            width: 320,
            height: 240,
        });
    });

    it('reopening a singleton brings it back and merges its props', () => {
        const first = act.open({
            appId: 'board',
            title: 'Board',
            icon: 'board',
            props: { tab: 'new' },
        });
        const state = run(
            first,
            paint,
            act.minimise('board'),
            act.open({
                appId: 'board',
                title: 'Board',
                icon: 'board',
                props: { threadId: 't1' },
            }),
        );
        expect(Object.keys(state.windows)).toEqual(['board', 'paint']);
        expect(at(state, 'board')).toMatchObject({
            minimized: false,
            props: { tab: 'new', threadId: 't1' },
        });
        expect(state.focusedId).toBe('board');
        expect(state.order.at(-1)).toBe('board');
    });

    it('opens another instance when the program is not a singleton', () => {
        const chat = act.open({
            appId: 'chat',
            title: 'Chat',
            icon: 'chat',
            singleton: false,
        });
        const state = run(chat, chat);
        expect(Object.keys(state.windows)).toEqual(['chat-1', 'chat-2']);
    });

    it('uses an explicit instance id', () => {
        const state = run(
            act.open({
                appId: 'chat',
                id: 'dm-1',
                title: 'Denise',
                icon: 'chat',
            }),
        );
        expect(at(state, 'dm-1').appId).toBe('chat');
    });

    it('closes the Start menu', () => {
        const state = run(act.startMenu(true), notepad);
        expect(state.startMenuOpen).toBe(false);
    });
});

describe('focus', () => {
    it('raises a window to the front', () => {
        const state = run(notepad, paint, act.focus('notepad'));
        expect(at(state, 'notepad').zIndex).toBeGreaterThan(
            at(state, 'paint').zIndex,
        );
        expect(state.focusedId).toBe('notepad');
        expect(state.order).toEqual(['paint', 'notepad']);
    });

    it('is a no-op on the front window', () => {
        const state = run(notepad, paint);
        expect(windowReducer(state, act.focus('paint'))).toBe(state);
    });

    it('ignores unknown windows', () => {
        const state = run(notepad);
        for (const action of [
            act.focus('nope'),
            act.close('nope'),
            act.minimise('nope'),
            act.restore('nope'),
            act.maximise('nope'),
            act.toggleMaximise('nope'),
            act.move('nope', { x: 1, y: 1 }),
            act.setProps('nope', {}),
            act.snap('nope', 'left', area),
        ])
            expect(windowReducer(state, action)).toBe(state);
    });
});

describe('close', () => {
    it('removes the window and focuses the next one down', () => {
        const state = run(notepad, paint, act.close('paint'));
        expect(state.windows.paint).toBeUndefined();
        expect(state.order).toEqual(['notepad']);
        expect(state.focusedId).toBe('notepad');
    });

    it('leaves nothing focused when the last window closes', () => {
        expect(run(notepad, act.close('notepad')).focusedId).toBeNull();
    });

    it('keeps the focus when a background window closes', () => {
        expect(run(notepad, paint, act.close('notepad')).focusedId).toBe(
            'paint',
        );
    });
});

describe('minimise and restore', () => {
    it('minimises and passes focus to the next visible window', () => {
        const state = run(notepad, paint, act.minimise('paint'));
        expect(at(state, 'paint').minimized).toBe(true);
        expect(state.focusedId).toBe('notepad');
        expect(windowReducer(state, act.minimise('paint'))).toBe(state);
    });

    it('focuses nothing when every window is minimised', () => {
        const state = run(
            notepad,
            paint,
            act.minimise('paint'),
            act.minimise('notepad'),
        );
        expect(state.focusedId).toBeNull();
    });

    it('restores a minimised window to the front', () => {
        const state = run(notepad, paint, act.minimise('notepad'));
        const restored = windowReducer(state, act.restore('notepad'));
        expect(at(restored, 'notepad').minimized).toBe(false);
        expect(restored.focusedId).toBe('notepad');
        expect(at(restored, 'notepad').zIndex).toBe(restored.zCounter);
    });

    it('restores a minimised maximised window still maximised', () => {
        const state = run(
            notepad,
            act.maximise('notepad'),
            act.minimise('notepad'),
            act.restore('notepad'),
        );
        expect(at(state, 'notepad')).toMatchObject({
            minimized: false,
            maximized: true,
        });
    });

    it('restore un-maximises a visible maximised window', () => {
        const state = run(
            notepad,
            act.maximise('notepad'),
            act.restore('notepad'),
        );
        expect(at(state, 'notepad').maximized).toBe(false);
    });

    it('focusing a minimised window restores it', () => {
        const state = run(
            notepad,
            paint,
            act.minimise('notepad'),
            act.focus('notepad'),
        );
        expect(at(state, 'notepad').minimized).toBe(false);
    });
});

describe('maximise', () => {
    it('keeps the normal bounds to come back to', () => {
        const state = run(notepad, act.maximise('notepad'));
        expect(at(state, 'notepad')).toMatchObject({
            maximized: true,
            x: 100,
            y: 80,
            width: 400,
            height: 300,
        });
        const back = windowReducer(state, act.toggleMaximise('notepad'));
        expect(at(back, 'notepad')).toMatchObject({
            maximized: false,
            x: 100,
            y: 80,
        });
    });

    it('toggles', () => {
        const state = run(notepad, act.toggleMaximise('notepad'));
        expect(at(state, 'notepad').maximized).toBe(true);
        expect(windowReducer(state, act.maximise('notepad'))).toBe(state);
    });
});

describe('move and resize', () => {
    it('moves inside the desktop', () => {
        const state = run(
            notepad,
            act.move('notepad', { x: 300, y: 200 }, area),
        );
        expect(at(state, 'notepad')).toMatchObject({ x: 300, y: 200 });
    });

    it('clamps a move to the desktop', () => {
        const state = run(
            notepad,
            act.move('notepad', { x: -50, y: 900 }, area),
        );
        expect(at(state, 'notepad')).toMatchObject({ x: 0, y: 400 });
    });

    it('is a no-op when nothing changes', () => {
        const state = run(notepad);
        expect(
            windowReducer(state, act.move('notepad', { x: 100, y: 80 })),
        ).toBe(state);
    });

    it('does not move a maximised window', () => {
        const state = run(notepad, act.maximise('notepad'));
        expect(windowReducer(state, act.move('notepad', { x: 5, y: 5 }))).toBe(
            state,
        );
    });

    it('resizes with a minimum size and inside the desktop', () => {
        const state = run(
            notepad,
            act.resize(
                'notepad',
                { x: 700, y: 80, width: 100, height: 900 },
                { minSize: { width: 240, height: 160 }, area },
            ),
        );
        expect(at(state, 'notepad')).toMatchObject({
            x: 700,
            y: 0,
            width: 240,
            height: 700,
        });
    });
});

const leafOf = (state: WindowManagerState, id: string) => {
    const place = placeOf(state, id);
    if (place?.kind !== 'dock') throw new Error(`${id} is not docked`);
    return place.leaf;
};

const shape = (node: WindowManagerState['dock']): unknown =>
    node.kind === 'split'
        ? { [node.axis]: node.children.map(shape) }
        : node.kind === 'desktop'
          ? 'desktop'
          : node.tabs.join('+');

const calc = act.open({
    appId: 'calc',
    title: 'Calc',
    icon: 'calculator',
    bounds: { x: 300, y: 300, width: 200, height: 200 },
    area,
});

describe('snap', () => {
    it('docks beside the Desktop on the left or right', () => {
        const left = run(notepad, act.snap('notepad', 'left', area));
        expect(shape(left.dock)).toEqual({ row: ['notepad', 'desktop'] });
        expect(left.focusedId).toBe('notepad');
        const right = run(paint, act.snap('paint', 'right', area));
        expect(shape(right.dock)).toEqual({ row: ['desktop', 'paint'] });
    });

    it('snapping to the top maximises', () => {
        const state = run(notepad, act.snap('notepad', 'top', area));
        expect(at(state, 'notepad')).toMatchObject({
            maximized: true,
            x: 100,
            width: 400,
        });
    });
});

describe('docking', () => {
    it('keeps the floating bounds of a docked window for later', () => {
        const state = run(
            notepad,
            act.dock('notepad', 'left'),
            act.float('notepad', { x: 40, y: 50 }, { area }),
        );
        expect(shape(state.dock)).toBe('desktop');
        expect(at(state, 'notepad')).toMatchObject({
            x: 40,
            y: 50,
            width: 400,
            height: 300,
        });
        expect(placeOf(state, 'notepad')?.kind).toBe('float');
    });

    it('leaves the Desktop between windows docked on either side', () => {
        const state = run(
            notepad,
            paint,
            act.dock('notepad', 'left'),
            act.dock('paint', 'right'),
        );
        expect(shape(state.dock)).toEqual({
            row: ['notepad', 'desktop', 'paint'],
        });
        const root = state.dock;
        if (root.kind !== 'split') throw new Error('split');
        const [a = 0, b = 0, c = 0] = root.sizes;
        expect(a / (a + b + c)).toBeCloseTo(1 / 3);
        expect(c / (a + b + c)).toBeCloseTo(1 / 3);
    });

    it('docks on the edge of a window by sharing its place', () => {
        const state = run(
            notepad,
            paint,
            act.dock('notepad', 'left'),
            act.dock('paint', 'bottom', {
                target: leafOf(
                    run(notepad, act.dock('notepad', 'left')),
                    'notepad',
                ).id,
            }),
        );
        expect(shape(state.dock)).toEqual({
            row: [{ column: ['notepad', 'paint'] }, 'desktop'],
        });
    });

    it('nests as deep as you like', () => {
        let state = run(notepad, act.dock('notepad', 'left'));
        const ids = ['a', 'b', 'c', 'd'];
        const sides = ['right', 'bottom', 'right', 'bottom'] as const;
        let previous = 'notepad';
        ids.forEach((id, i) => {
            state = windowReducer(
                state,
                act.open({ appId: id, title: id, icon: 'document', area }),
            );
            state = windowReducer(
                state,
                act.dock(id, sides[i] ?? 'right', {
                    target: leafOf(state, previous).id,
                }),
            );
            previous = id;
        });
        expect(shape(state.dock)).toEqual({
            row: [
                'notepad',
                { column: ['a', { row: ['b', { column: ['c', 'd'] }] }] },
                'desktop',
            ],
        });
    });

    it('closing a docked window gives its place to its neighbours', () => {
        const state = run(
            notepad,
            paint,
            act.dock('notepad', 'left'),
            act.dock('paint', 'right'),
            act.close('notepad'),
        );
        expect(shape(state.dock)).toEqual({ row: ['desktop', 'paint'] });
        const last = run(
            notepad,
            act.dock('notepad', 'left'),
            act.close('notepad'),
        );
        expect(last.dock).toEqual(emptyDesktop.dock);
    });

    it('a collapsed split merges into its parent', () => {
        const docked = run(notepad, paint, calc, act.dock('notepad', 'left'));
        const nested = [
            act.dock('paint', 'bottom', {
                target: leafOf(docked, 'notepad').id,
            }),
        ].reduce(windowReducer, docked);
        const three = windowReducer(
            nested,
            act.dock('calc', 'right', { target: leafOf(nested, 'paint').id }),
        );
        expect(shape(three.dock)).toEqual({
            row: [
                { column: ['notepad', { row: ['paint', 'calc'] }] },
                'desktop',
            ],
        });
        const merged = windowReducer(three, act.close('notepad'));
        expect(shape(merged.dock)).toEqual({
            row: ['paint', 'calc', 'desktop'],
        });
    });

    it('moves a docked window to another edge whole', () => {
        const state = run(
            notepad,
            paint,
            act.dock('notepad', 'left'),
            act.dock('paint', 'right'),
            act.dock('notepad', 'right', {
                target: leafOf(
                    run(
                        notepad,
                        paint,
                        act.dock('notepad', 'left'),
                        act.dock('paint', 'right'),
                    ),
                    'paint',
                ).id,
            }),
        );
        expect(shape(state.dock)).toEqual({
            row: ['desktop', 'paint', 'notepad'],
        });
    });

    it('refuses to dock a window onto itself', () => {
        const state = run(notepad, act.dock('notepad', 'left'));
        expect(
            windowReducer(
                state,
                act.dock('notepad', 'right', {
                    target: leafOf(state, 'notepad').id,
                }),
            ),
        ).toBe(state);
    });

    it('resizes a split by its weights', () => {
        const state = run(notepad, act.dock('notepad', 'left'));
        const resized = windowReducer(
            state,
            act.resizeSplit(state.dock.id, [3, 1]),
        );
        expect(resized.dock).toMatchObject({ sizes: [3, 1] });
        expect(
            windowReducer(resized, act.resizeSplit(state.dock.id, [1])),
        ).toBe(resized);
        expect(
            windowReducer(resized, act.resizeSplit(state.dock.id, [1, -1])),
        ).toBe(resized);
    });

    it('a minimised docked window gives up its place and comes back to it', () => {
        const state = run(
            notepad,
            paint,
            act.dock('notepad', 'left'),
            act.minimise('notepad'),
        );
        expect(shape(state.dock)).toEqual({ row: ['notepad', 'desktop'] });
        expect(isVisible(state, 'notepad')).toBe(false);
        expect(state.focusedId).toBe('paint');
        const back = windowReducer(state, act.restore('notepad'));
        expect(isVisible(back, 'notepad')).toBe(true);
        expect(back.focusedId).toBe('notepad');
    });
});

describe('tabs', () => {
    it('groups floating windows into one frame', () => {
        const state = run(notepad, paint, act.tab('paint', 'notepad'));
        expect(placeOf(state, 'paint')).toMatchObject({
            kind: 'float',
            host: 'notepad',
            tabs: ['notepad', 'paint'],
            active: 'paint',
        });
        expect(isVisible(state, 'notepad')).toBe(false);
        expect(isVisible(state, 'paint')).toBe(true);
        const switched = windowReducer(state, act.focus('notepad'));
        expect(placeOf(switched, 'notepad')?.active).toBe('notepad');
    });

    it('tears a tab off to float on its own', () => {
        const state = run(
            notepad,
            paint,
            act.tab('paint', 'notepad'),
            act.float('paint', { x: 10, y: 20 }, { area, whole: false }),
        );
        expect(state.groups).toEqual({});
        expect(at(state, 'paint')).toMatchObject({ x: 10, y: 20 });
        expect(placeOf(state, 'notepad')?.tabs).toEqual(['notepad']);
    });

    it('closing the host hands the frame to the next tab', () => {
        const state = run(
            notepad,
            paint,
            calc,
            act.tab('paint', 'notepad'),
            act.tab('calc', 'notepad'),
            act.close('notepad'),
        );
        expect(placeOf(state, 'calc')).toMatchObject({
            host: 'calc',
            tabs: ['paint', 'calc'],
        });
        expect(at(state, 'calc')).toMatchObject({ x: 100, y: 80 });
        expect(state.focusedId).toBe('calc');
    });

    it('docks a whole tab group and floats it back', () => {
        const grouped = run(notepad, paint, act.tab('paint', 'notepad'));
        const docked = windowReducer(grouped, act.dock('paint', 'left'));
        expect(shape(docked.dock)).toEqual({
            row: ['notepad+paint', 'desktop'],
        });
        expect(docked.groups).toEqual({});
        const floated = windowReducer(
            docked,
            act.float('paint', { x: 0, y: 0 }, { area }),
        );
        expect(placeOf(floated, 'notepad')).toMatchObject({
            kind: 'float',
            host: 'paint',
            tabs: ['notepad', 'paint'],
        });
    });

    it('tabs into a docked window', () => {
        const state = run(
            notepad,
            paint,
            act.dock('notepad', 'left'),
            act.tab('paint', 'notepad'),
        );
        expect(shape(state.dock)).toEqual({
            row: ['notepad+paint', 'desktop'],
        });
        expect(state.focusedId).toBe('paint');
        expect(windowReducer(state, act.tab('paint', 'notepad'))).toBe(state);
    });

    it('minimising a frame minimises every tab in it', () => {
        const state = run(
            notepad,
            paint,
            act.tab('paint', 'notepad'),
            act.minimise('paint'),
        );
        expect(at(state, 'notepad').minimized).toBe(true);
        expect(at(state, 'paint').minimized).toBe(true);
        const back = windowReducer(state, act.focus('notepad'));
        expect(at(back, 'paint').minimized).toBe(false);
        expect(placeOf(back, 'notepad')?.active).toBe('notepad');
    });
});

describe('the camera', () => {
    const trellis = () => {
        const docked = run(
            notepad,
            paint,
            calc,
            act.dock('notepad', 'left'),
            act.dock('calc', 'right'),
        );
        return windowReducer(
            docked,
            act.dock('paint', 'bottom', {
                target: leafOf(docked, 'notepad').id,
            }),
        );
    };

    it('frames a docked window on its own, and goes back', () => {
        const state = trellis();
        const leaf = leafOf(state, 'notepad').id;
        const framed = windowReducer(state, act.frame('notepad'));
        expect(currentView(framed)).toBe(leaf);
        expect(framed.focusedId).toBe('notepad');
        expect(isVisible(framed, 'calc')).toBe(false);
        const back = windowReducer(framed, act.frame('notepad'));
        expect(back.view).toBeNull();
    });

    it('maximising a docked window frames it', () => {
        const state = trellis();
        const framed = windowReducer(state, act.toggleMaximise('paint'));
        expect(currentView(framed)).toBe(leafOf(state, 'paint').id);
        expect(windowReducer(framed, act.restore('paint')).view).toBeNull();
    });

    it('steps out and in a level', () => {
        const state = windowReducer(trellis(), act.frame('paint'));
        const out = windowReducer(state, act.zoomOut());
        const column = out.view;
        expect(column).not.toBeNull();
        expect(currentView(out)).not.toBe(leafOf(state, 'paint').id);
        expect(isVisible(out, 'notepad')).toBe(true);
        expect(isVisible(out, 'paint')).toBe(true);
        expect(windowReducer(out, act.zoomOut()).view).toBeNull();
        const into = windowReducer(out, act.zoomIn());
        expect(currentView(into)).toBe(leafOf(state, 'paint').id);
    });

    it('moves to the neighbouring space', () => {
        const state = windowReducer(trellis(), act.frame('notepad'));
        const right = windowReducer(state, act.neighbour('right'));
        expect(currentView(right)).toBe('desktop');
        const down = windowReducer(state, act.neighbour('bottom'));
        expect(currentView(down)).toBe(leafOf(state, 'paint').id);
        expect(down.focusedId).toBe('paint');
        expect(windowReducer(state, act.neighbour('left'))).toBe(state);
    });

    it('moves the focus between spaces when showing everything', () => {
        const state = [
            act.open({ appId: 'free', title: 'Free', icon: 'document', area }),
            act.focus('notepad'),
        ].reduce(windowReducer, trellis());
        const right = windowReducer(state, act.neighbour('right'));
        expect(right.view).toBeNull();
        expect(right.focusedId).toBe('free');
        const across = windowReducer(right, act.neighbour('right'));
        expect(across.focusedId).toBe('calc');
        expect(windowReducer(across, act.neighbour('right'))).toBe(across);
    });

    it('goes back and forward like a browser', () => {
        const state = trellis();
        const a = windowReducer(state, act.frame('notepad'));
        const b = windowReducer(a, act.neighbour('right'));
        const back = windowReducer(b, act.back());
        expect(back.view).toBe(a.view);
        const forward = windowReducer(back, act.forward());
        expect(forward.view).toBe(b.view);
        expect(windowReducer(state, act.back())).toBe(state);
    });

    it('saves views and goes to them', () => {
        const framed = windowReducer(trellis(), act.frame('paint'));
        const saved = windowReducer(framed, act.saveView(2));
        const away = windowReducer(saved, act.zoom(null));
        expect(away.view).toBeNull();
        const shown = windowReducer(away, act.showView(2));
        expect(shown.view).toBe(framed.view);
        expect(windowReducer(away, act.showView(5))).toBe(away);
        expect(windowReducer(away, act.saveView(12))).toBe(away);
    });

    it('reveals a window that is out of view when it is focused', () => {
        const framed = windowReducer(trellis(), act.frame('notepad'));
        const revealed = windowReducer(framed, act.focus('calc'));
        expect(isVisible(revealed, 'calc')).toBe(true);
        expect(revealed.focusedId).toBe('calc');
        const opened = windowReducer(
            framed,
            act.open({ appId: 'new', title: 'New', icon: 'document', area }),
        );
        expect(isVisible(opened, 'new')).toBe(true);
    });

    it('hides and shows the Desktop', () => {
        const state = trellis();
        const hidden = windowReducer(state, act.toggleDesktop());
        expect(hidden.desktopHidden).toBe(true);
        expect(placeOf(hidden, hidden.focusedId ?? '')?.kind).toBe('dock');
        const shown = windowReducer(hidden, act.toggleDesktop());
        expect(shown.desktopHidden).toBe(false);
        const alone = run(notepad);
        expect(windowReducer(alone, act.toggleDesktop())).toBe(alone);
    });

    it('a framed view survives the windows around it closing', () => {
        const state = windowReducer(trellis(), act.frame('paint'));
        const closed = windowReducer(state, act.close('notepad'));
        expect(currentView(closed)).toBe(leafOf(state, 'paint').id);
        const gone = windowReducer(closed, act.close('paint'));
        expect(gone.view).toBeNull();
    });
});

describe('props and the Start menu', () => {
    it('replaces props', () => {
        const props = { roomId: 'r1' };
        const state = run(notepad, act.setProps('notepad', props));
        expect(at(state, 'notepad').props).toBe(props);
        expect(windowReducer(state, act.setProps('notepad', props))).toBe(
            state,
        );
    });

    it('retitles a window and keeps the state when nothing changed', () => {
        const state = run(notepad, act.setTitle('notepad', 'Notes', 'chat'));
        expect(at(state, 'notepad').title).toBe('Notes');
        expect(at(state, 'notepad').icon).toBe('chat');
        expect(windowReducer(state, act.setTitle('notepad', 'Notes'))).toBe(
            state,
        );
        expect(windowReducer(state, act.setTitle('nope', 'x'))).toBe(state);
    });

    it('opens, closes and toggles the Start menu', () => {
        const opened = run(act.startMenu());
        expect(opened.startMenuOpen).toBe(true);
        expect(windowReducer(opened, act.startMenu(true))).toBe(opened);
        expect(windowReducer(opened, act.startMenu()).startMenuOpen).toBe(
            false,
        );
    });

    it('never mutates the state it was given', () => {
        const state = run(notepad, paint);
        const frozen = JSON.stringify(state);
        for (const action of [
            act.focus('notepad'),
            act.minimise('paint'),
            act.snap('notepad', 'left', area),
            act.close('notepad'),
            act.setProps('paint', { a: 1 }),
        ])
            windowReducer(state, action);
        expect(JSON.stringify(state)).toBe(frozen);
    });
});
