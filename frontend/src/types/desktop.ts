import {
    type DockNode,
    emptyDesktop,
    type WindowManagerState,
} from '@partytown/ui';
import * as v from 'valibot';

const dockNode: v.GenericSchema<DockNode> = v.lazy(() =>
    v.variant('kind', [
        v.object({
            kind: v.literal('tabs'),
            id: v.string(),
            tabs: v.array(v.string()),
            active: v.string(),
        }),
        v.object({ kind: v.literal('desktop'), id: v.string() }),
        v.object({
            kind: v.literal('split'),
            id: v.string(),
            axis: v.picklist(['row', 'column']),
            children: v.array(dockNode),
            sizes: v.array(v.number()),
        }),
    ]),
);

const view = v.nullable(v.string());

const tabGroup = v.object({ tabs: v.array(v.string()), active: v.string() });

const windowSnapshot = v.object({
    x: v.number(),
    y: v.number(),
    width: v.number(),
    height: v.number(),
});

const RENAMED: Record<string, { appId: string; title: string }> = {
    cdu: { appId: 'works', title: 'The Works' },
};

export const desktopLayoutSchema = v.object({
    windows: v.optional(
        v.fallback(
            v.record(
                v.string(),
                v.pipe(
                    v.object({
                        id: v.string(),
                        appId: v.optional(v.fallback(v.string(), ''), ''),
                        title: v.string(),
                        icon: v.string(),
                        x: v.number(),
                        y: v.number(),
                        width: v.number(),
                        height: v.number(),
                        zIndex: v.number(),
                        minimized: v.optional(
                            v.fallback(v.boolean(), false),
                            false,
                        ),
                        maximized: v.optional(
                            v.fallback(v.boolean(), false),
                            false,
                        ),
                        restoreBounds: v.optional(
                            v.fallback(v.nullable(windowSnapshot), null),
                            null,
                        ),
                        props: v.optional(
                            v.fallback(v.record(v.string(), v.unknown()), {}),
                            {},
                        ),
                    }),
                    v.transform((w) => ({ ...w, ...RENAMED[w.appId || w.id] })),
                ),
            ),
            {},
        ),
        {},
    ),
    order: v.optional(v.fallback(v.array(v.string()), []), []),
    focusedId: v.fallback(v.nullable(v.string()), null),
    zCounter: v.optional(v.fallback(v.number(), 0), 0),
    startMenuOpen: v.optional(v.fallback(v.boolean(), false), false),
    dock: v.optional(
        v.fallback(dockNode, emptyDesktop.dock),
        emptyDesktop.dock,
    ),
    groups: v.optional(v.fallback(v.record(v.string(), tabGroup), {}), {}),
    view: v.optional(v.fallback(view, null), null),
    back: v.optional(v.fallback(v.array(view), []), []),
    ahead: v.optional(v.fallback(v.array(view), []), []),
    views: v.optional(v.fallback(v.record(v.string(), view), {}), {}),
    desktopHidden: v.optional(v.fallback(v.boolean(), false), false),
    serial: v.optional(v.fallback(v.number(), 0), 0),
});

type KitState<T extends WindowManagerState> = T;

export type DesktopLayoutState = KitState<
    v.InferOutput<typeof desktopLayoutSchema>
>;
