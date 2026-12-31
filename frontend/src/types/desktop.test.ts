import * as v from 'valibot';
import { describe, expect, it } from 'vitest';
import { findProgram } from '../lib/window-presets';
import { desktopLayoutSchema } from './desktop';

const saved = (id: string, appId?: string, title = 'C:\\CDU\\') => ({
    id,
    appId,
    title,
    icon: 'cdu',
    x: 260,
    y: 90,
    width: 820,
    height: 560,
    zIndex: 1,
});

const restored = (window: ReturnType<typeof saved>) =>
    v.parse(desktopLayoutSchema, {
        windows: { [window.id]: window },
        order: [window.id],
        focusedId: window.id,
        dock: {
            kind: 'split',
            id: 's1',
            axis: 'row',
            sizes: [0.5, 0.5],
            children: [
                { kind: 'desktop', id: 'desktop' },
                {
                    kind: 'tabs',
                    id: 't1',
                    tabs: [window.id],
                    active: window.id,
                },
            ],
        },
    });

describe('a saved layout', () => {
    it.each([
        ['by its app id', saved('w-7', 'cdu')],
        ['by its window id', saved('cdu')],
    ])('opens the CDU window as The Works, %s', (_, window) => {
        const layout = restored(window);
        const back = layout.windows[window.id];
        expect(back).toMatchObject({
            id: window.id,
            appId: 'works',
            title: 'The Works',
            x: 260,
            width: 820,
        });
        expect(findProgram(back.appId)).toBeDefined();
        expect(layout.focusedId).toBe(window.id);
        expect(layout.dock).toMatchObject({
            children: [{}, { tabs: [window.id] }],
        });
    });

    it('leaves other windows as they were', () => {
        const window = saved('w-8', 'board', 'Partyboard');
        expect(restored(window).windows['w-8']).toMatchObject(window);
    });
});
