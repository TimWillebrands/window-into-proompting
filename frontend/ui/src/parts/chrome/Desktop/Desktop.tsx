import {
    type ComponentPropsWithRef,
    createContext,
    type KeyboardEvent,
    type MouseEvent,
    memo,
    type ReactNode,
    type PointerEvent as ReactPointerEvent,
    type RefObject,
    useContext,
    useEffect,
    useLayoutEffect,
    useRef,
    useState,
} from 'react';
import { flushSync } from 'react-dom';
import { type SkinName, skinOf } from '../../../../skins';
import { Icon, type IconName, type IconSize, iconNames } from '../../icons';
import { ContextMenu, useContextMenu } from '../ContextMenu/ContextMenu';
import type { MenuEntry } from '../ContextMenu/menu';
import { StartButton } from '../StartButton/StartButton';
import { Taskbar, TaskbarButton } from '../Taskbar/Taskbar';
import { morph, taskbarButtonElement, windowElement } from '../transitions';
import { Window } from '../Window/Window';
import {
    arrange,
    bestFit,
    type DockSide,
    desktopNodeId,
    findNode,
    leaves,
    moveSeam,
    type Rect,
    type Seam,
} from '../WindowManager/dock';
import {
    clampBounds,
    currentView,
    type ManagedWindow,
    placeOf,
    shownOf,
    type WindowAction,
    type WindowBounds,
    type WindowManagerState,
    type WindowPlace,
    type WindowSize,
    windowActions,
    windowReducer,
} from '../WindowManager/WindowManager';
import { DockTile } from './DockTile';
import {
    type DropFloat,
    type DropSpace,
    type DropZone,
    follow,
    type Grip,
    grips,
    resized,
    zoneAt,
    zoneKey,
} from './gestures';
import {
    type Area,
    below,
    type Layout,
    layOut,
    type Placement,
    placeStyle,
    seamLengths,
    seamWidth,
    styleOf,
    windowDomId,
    withSizes,
} from './layout';
import { glide, sameRect, stopGlide } from './motion';
import { shortcutAction, shortcutLabels } from './shortcuts';
import { TabStrip } from './TabStrip';

export type ProgramWindow = { id: string; title: string };

export type Program = {
    id: string;
    title: string;
    icon: string;
    render: (
        props: Record<string, unknown>,
        window: ProgramWindow,
    ) => ReactNode;
    defaultBounds?: Partial<WindowBounds>;
    minSize?: WindowSize;
    singleton?: boolean;
    skin?: SkinName;
};

export type LaunchOptions = {
    id?: string;
    title?: string;
    icon?: string;
    props?: Record<string, unknown>;
    area?: WindowSize;
};

export type DesktopProps = Omit<ComponentPropsWithRef<'div'>, 'children'> & {
    state: WindowManagerState;
    onAction: (action: WindowAction) => void;
    programs: readonly Program[];
    renderIcon?: (icon: string, size: IconSize) => ReactNode;
    wallpaper?: ReactNode;
    icons?: ReactNode;
    start?: ReactNode;
    startMenu?: ReactNode;
    tray?: ReactNode;
    desktopMenu?: MenuEntry[];
    minSize?: WindowSize;
    tileBelow?: WindowSize;
    shortcuts?: boolean;
    children?: ReactNode;
};

const morphName = 'ui-window-morph';
const edgeReach = 8;
const desktopReach = 24;
const dwellMs = 450;
const dwellSlop = 8;
const seamFloor = 48;
const seamStep = 24;
const wheelStep = 60;
const defaultMinSize: WindowSize = { width: 360, height: 240 };
const defaultTileBelow: WindowSize = { width: 200, height: 140 };
const fallbackGap = 6;
const fallbackTabs = 26;
const liftedZ = 9500;

const sides: readonly DockSide[] = ['left', 'right', 'top', 'bottom'];

const sideLabels: Record<DockSide, string> = {
    left: 'Left',
    right: 'Right',
    top: 'Top',
    bottom: 'Bottom',
};

export function measureDesktopArea(): WindowSize | undefined {
    if (typeof document === 'undefined') return undefined;
    const area =
        document.querySelector('.ui-desktop-region') ??
        document.querySelector('.ui-desktop-area');
    if (!area) return undefined;
    return { width: area.clientWidth, height: area.clientHeight };
}

export function launchProgram(
    program: Program,
    options: LaunchOptions = {},
): WindowAction {
    return windowActions.open({
        appId: program.id,
        id: options.id,
        title: options.title ?? program.title,
        icon: options.icon ?? program.icon,
        singleton: program.singleton,
        bounds: program.defaultBounds,
        props: options.props,
        area: options.area ?? measureDesktopArea(),
    });
}

const MinimisedContext = createContext(false);

export const useWindowMinimised = () => useContext(MinimisedContext);

const canMaximise = (program: Program | undefined) =>
    skinOf(program?.skin)?.maximise !== false;

const isIconName = (icon: string): icon is IconName =>
    (iconNames as readonly string[]).includes(icon);

const iconOf = (icon: string, size: IconSize) => (
    <Icon name={isIconName(icon) ? icon : 'document'} size={size} />
);

const focusWindowElement = (id: string | null) => {
    if (!id) return;
    requestAnimationFrame(() => {
        const element = windowElement(id);
        if (element instanceof HTMLElement)
            element.focus({ preventScroll: true });
    });
};

const px = (element: Element, name: string, fallback: number) => {
    const value = Number.parseFloat(
        getComputedStyle(element).getPropertyValue(name),
    );
    return Number.isFinite(value) ? value : fallback;
};

function useArea(ref: RefObject<HTMLDivElement | null>) {
    const [area, setArea] = useState<Area>();
    useLayoutEffect(() => {
        const element = ref.current;
        if (!element) return;
        const update = () => {
            const next = {
                width: element.clientWidth,
                height: element.clientHeight,
                gap: px(element, '--ui-dock-gap', fallbackGap),
                tabs: px(element, '--ui-dock-tabs', fallbackTabs),
            };
            setArea((previous) =>
                previous?.width === next.width &&
                previous.height === next.height &&
                previous.gap === next.gap &&
                previous.tabs === next.tabs
                    ? previous
                    : next,
            );
        };
        update();
        const observer = new ResizeObserver(update);
        observer.observe(element);
        return () => observer.disconnect();
    }, [ref]);
    return area;
}

const ProgramContent = memo(function ProgramContent({
    program,
    id,
    title,
    props,
}: {
    program: Program;
    id: string;
    title: string;
    props: Record<string, unknown>;
}) {
    return program.render(props, { id, title });
});

type DesktopWindowProps = {
    placement: Placement;
    focused: boolean;
    renderIcon: (icon: string, size: IconSize) => ReactNode;
    frameRef: (id: string, element: HTMLDivElement | null) => void;
    onAction: (action: WindowAction) => void;
    onFocusIn: (id: string) => void;
    onTitleDown: (event: ReactPointerEvent<HTMLElement>, id: string) => void;
    onGripDown: (
        event: ReactPointerEvent<HTMLElement>,
        id: string,
        grip: Grip,
    ) => void;
    onMinimise: (id: string) => void;
    onClose: (id: string) => void;
    onSystemMenu: (
        event: MouseEvent<Element>,
        id: string,
        whole: boolean,
    ) => void;
};

function DesktopWindow({
    placement,
    focused,
    renderIcon,
    frameRef,
    onAction,
    onFocusIn,
    onTitleDown,
    onGripDown,
    onMinimise,
    onClose,
    onSystemMenu,
}: DesktopWindowProps) {
    const { entry, program, rect, hidden, away } = placement;
    const look = skinOf(program.skin);
    const maximisable = canMaximise(program);
    const maximised = maximisable && (placement.maximised || placement.filled);
    const resizable = !placement.docked && !placement.maximised && !hidden;
    return (
        // biome-ignore lint/a11y/noStaticElementInteractions: a press anywhere in a window brings it to the front, as on any desktop
        <div
            ref={(element) => frameRef(entry.id, element)}
            className="ui-desktop-window"
            data-docked={placement.docked ? '' : undefined}
            data-maximised={maximised ? '' : undefined}
            data-minimised={entry.minimized ? '' : undefined}
            data-hidden={hidden && !entry.minimized ? '' : undefined}
            data-away={away ? '' : undefined}
            inert={hidden || away || undefined}
            style={placeStyle(rect, placement.z)}
            onPointerDownCapture={() => onAction(windowActions.focus(entry.id))}
            onFocus={() => onFocusIn(entry.id)}
            onContextMenu={(event) => {
                const target = event.target as Element;
                const bar = target.closest('.ui-window-titlebar');
                const own = bar?.closest('.ui-desktop-window');
                const self =
                    target instanceof HTMLElement &&
                    target.matches('.ui-window');
                if ((bar && own === event.currentTarget) || self)
                    onSystemMenu(event, entry.id, true);
            }}
        >
            <Window
                id={windowDomId(entry.id)}
                windowId={entry.id}
                title={entry.title}
                icon={renderIcon(
                    entry.icon,
                    look?.titleBar === 'tall' ? 32 : 16,
                )}
                skin={program.skin}
                active={focused}
                maximised={maximised}
                tabIndex={-1}
                onPointerDown={(event) => {
                    const bar = (event.target as Element).closest(
                        '.ui-window-titlebar',
                    );
                    if (bar?.parentElement === event.currentTarget)
                        onTitleDown(event, entry.id);
                }}
                onMinimise={() => onMinimise(entry.id)}
                onMaximise={() =>
                    onAction(windowActions.toggleMaximise(entry.id))
                }
                onClose={() => onClose(entry.id)}
            >
                <MinimisedContext.Provider value={hidden || away}>
                    <ProgramContent
                        program={program}
                        id={entry.id}
                        title={entry.title}
                        props={entry.props}
                    />
                </MinimisedContext.Provider>
            </Window>
            {resizable &&
                grips.map((grip) => (
                    <span
                        key={grip}
                        className="ui-desktop-grip"
                        data-grip={grip}
                        aria-hidden="true"
                        onPointerDown={(event) =>
                            onGripDown(event, entry.id, grip)
                        }
                    />
                ))}
        </div>
    );
}

type DropPreview = { rect: Rect; kind: 'dock' | 'tab' };

type Ghost = { title: string; icon: string; rect: Rect };

export function Desktop({
    state,
    onAction,
    programs,
    renderIcon = iconOf,
    wallpaper,
    icons,
    start,
    startMenu,
    tray,
    desktopMenu,
    minSize = defaultMinSize,
    tileBelow = defaultTileBelow,
    shortcuts = true,
    className,
    children,
    ...rest
}: DesktopProps) {
    const areaRef = useRef<HTMLDivElement>(null);
    const regionRef = useRef<HTMLDivElement>(null);
    const iconsRef = useRef<HTMLDivElement>(null);
    const ghostRef = useRef<HTMLDivElement>(null);
    const lassoRef = useRef<HTMLDivElement>(null);
    const area = useArea(areaRef);
    const menu = useContextMenu();
    const system = useContextMenu();
    const [systemFor, setSystemFor] = useState<{
        id: string;
        whole: boolean;
    } | null>(null);
    const [drop, setDrop] = useState<DropPreview | null>(null);
    const [ghost, setGhost] = useState<Ghost | null>(null);
    const [lasso, setLasso] = useState<Rect | null>(null);
    const [seamDrag, setSeamDrag] = useState<{
        split: string;
        sizes: number[];
    } | null>(null);
    const latest = useRef(state);
    latest.current = state;
    const act = useRef(onAction);
    act.current = onAction;
    const frames = useRef(new Map<string, HTMLDivElement>());
    const strips = useRef(new Map<string, HTMLDivElement>());
    const rendered = useRef(new Map<string, Rect>());
    const glideFrom = useRef(new Map<string, Rect>());
    const still = useRef(false);
    const lastArea = useRef<Area | undefined>(undefined);

    const programOf = (entry: ManagedWindow) =>
        programs.find((program) => program.id === (entry.appId || entry.id));

    const dock = seamDrag
        ? withSizes(state.dock, seamDrag.split, seamDrag.sizes)
        : state.dock;
    const layout = area
        ? layOut(state, dock, programOf, area, tileBelow)
        : undefined;
    const layoutRef = useRef(layout);
    layoutRef.current = layout;

    useLayoutEffect(() => {
        const current = layoutRef.current;
        const next = new Map<string, Rect>();
        const settled =
            current &&
            lastArea.current?.width === current.area.width &&
            lastArea.current.height === current.area.height;
        const from = glideFrom.current;
        const move = (
            key: string,
            element: HTMLElement | undefined,
            rect: Rect,
        ) => {
            next.set(key, rect);
            const before = from.get(key) ?? rendered.current.get(key);
            if (element && before && settled && !still.current)
                if (!sameRect(before, rect)) glide(element, before, rect);
        };
        for (const placement of current?.placements ?? []) {
            if (placement.hidden) continue;
            move(
                placement.entry.id,
                frames.current.get(placement.entry.id),
                placement.rect,
            );
            if (placement.striped) {
                const strip = {
                    ...placement.frame,
                    height: placement.frame.height - placement.rect.height,
                };
                move(
                    `strip:${placement.frameKey}`,
                    strips.current.get(placement.frameKey),
                    strip,
                );
            }
        }
        rendered.current = next;
        glideFrom.current = new Map();
        lastArea.current = current?.area;
    });

    const frameRef = (id: string, element: HTMLDivElement | null) => {
        if (element) frames.current.set(id, element);
        else frames.current.delete(id);
    };
    const stripRef = (key: string, element: HTMLDivElement | null) => {
        if (element) strips.current.set(key, element);
        else strips.current.delete(key);
    };

    const run = (action: WindowAction) => {
        const next = windowReducer(latest.current, action).focusedId;
        act.current(action);
        focusWindowElement(next);
    };

    const nextFocus = (action: WindowAction) =>
        windowReducer(latest.current, action).focusedId;

    const minimise = (id: string, moveFocus: boolean) => {
        const action = windowActions.minimise(id);
        const next = nextFocus(action);
        void morph({
            from: windowElement(id),
            to: () => taskbarButtonElement(id),
            update: () => onAction(action),
            name: morphName,
        }).then(() => {
            if (moveFocus) focusWindowElement(next);
        });
    };

    const unminimise = (id: string, action: WindowAction) => {
        void morph({
            from: taskbarButtonElement(id),
            to: () => windowElement(id),
            update: () => onAction(action),
            name: morphName,
        }).then(() => focusWindowElement(id));
    };

    const close = (id: string) => {
        const action = windowActions.close(id);
        const next = nextFocus(action);
        onAction(action);
        focusWindowElement(next);
    };

    const activate = (entry: ManagedWindow) => {
        const placement = layoutRef.current?.byId.get(entry.id);
        if (entry.minimized)
            unminimise(entry.id, windowActions.restore(entry.id));
        else if (placement?.tiled && placement.docked)
            run(windowActions.zoom(placement.docked));
        else if (latest.current.focusedId === entry.id && !placement?.away)
            minimise(entry.id, false);
        else run(windowActions.focus(entry.id));
    };

    const onFocusIn = (id: string) => {
        if (latest.current.focusedId !== id) onAction(windowActions.focus(id));
    };

    const desktopSize = (): WindowSize | undefined => {
        const desktop = layoutRef.current?.desktop;
        return desktop
            ? { width: desktop.width, height: desktop.height }
            : undefined;
    };

    const previewFor = (
        zone: DropZone,
        id: string,
        whole: boolean,
    ): DropPreview | null => {
        if (zone.kind === 'tab') return { rect: zone.frame, kind: 'tab' };
        const current = layoutRef.current;
        if (zone.kind !== 'dock' || !current) return null;
        const before = latest.current;
        const next = windowReducer(
            before,
            windowActions.dock(id, zone.side, { target: zone.target, whole }),
        );
        if (next === before) return null;
        const place = placeOf(next, id);
        if (place?.kind !== 'dock') return null;
        const shown = shownOf(next);
        const rect = arrange(next.dock, shown, currentView(next, shown), {
            area: current.area,
            gap: current.area.gap,
            tileBelow,
            seamWidth,
        }).rects.get(place.leaf.id);
        return rect ? { rect, kind: 'dock' } : null;
    };

    const dropTargets = (
        current: Layout,
        place: WindowPlace,
        whole: boolean,
    ) => {
        const { arrangement } = current;
        const ownLeaf =
            place.kind === 'dock' && (whole || place.tabs.length === 1)
                ? place.leaf.id
                : null;
        const spaces: DropSpace[] = [];
        const consider = (node: string, desktop: boolean, active?: string) => {
            const rect = arrangement.rects.get(node);
            if (
                !rect ||
                !arrangement.inView.has(node) ||
                arrangement.covered.has(node)
            )
                return;
            spaces.push({ node, rect, desktop, active, own: node === ownLeaf });
        };
        for (const leaf of leaves(current.state.dock))
            consider(leaf.id, false, leaf.active);
        consider(desktopNodeId, true);
        const floats: DropFloat[] = [];
        for (const placement of current.placements)
            if (
                !placement.docked &&
                !placement.hidden &&
                !placement.away &&
                placement.place.active === placement.entry.id
            )
                floats.push({
                    host: placement.frameKey,
                    active: placement.entry.id,
                    rect: placement.frame,
                    z: placement.z,
                    own:
                        place.kind === 'float' &&
                        placement.frameKey === place.host,
                });
        return { spaces, floats };
    };

    const startDrag = (
        event: ReactPointerEvent<HTMLElement>,
        id: string,
        whole: boolean,
    ) => {
        const current = layoutRef.current;
        const box = areaRef.current?.getBoundingClientRect();
        if (event.button !== 0 || !current || !box) return;
        const state = latest.current;
        const place = placeOf(state, id);
        const placement = current.byId.get(whole ? (place?.active ?? id) : id);
        if (!place || !placement) return;
        if (whole && place.kind === 'float' && placement.maximised) return;
        const startFrame = placement.frame;
        const strip = placement.striped
            ? startFrame.height - placement.rect.height
            : 0;
        const desktop = current.desktop;
        const own = state.windows[id];
        const floatSize =
            place.kind === 'float' && whole
                ? { width: startFrame.width, height: startFrame.height }
                : {
                      width: Math.min(
                          own?.width ?? startFrame.width,
                          desktop?.width ?? current.area.width,
                      ),
                      height: Math.min(
                          (own?.height ?? startFrame.height) +
                              (whole ? strip : 0),
                          desktop?.height ?? current.area.height,
                      ),
                  };
        const pressX = event.clientX - box.left;
        const pressY = event.clientY - box.top;
        const grab = {
            x:
                floatSize.width === startFrame.width
                    ? pressX - startFrame.x
                    : Math.min(
                          floatSize.width,
                          ((pressX - startFrame.x) / startFrame.width) *
                              floatSize.width,
                      ),
            y: Math.min(pressY - startFrame.y, floatSize.height),
        };
        const { spaces, floats } = dropTargets(current, place, whole);
        const windowEl = frames.current.get(placement.entry.id);
        const stripEl = strips.current.get(placement.frameKey);
        let latestFrame = startFrame;
        let zone: DropZone = { kind: 'none' };
        let key = '';
        let point = { x: pressX, y: pressY };
        let pause: { id: string; x: number; y: number } | null = null;
        let timer = 0;
        let dwelled: string | null = null;
        const paintAt = (frame: Rect) => {
            if (!whole) {
                const element = ghostRef.current;
                if (element)
                    Object.assign(element.style, styleOf(placeStyle(frame)));
                return;
            }
            if (stripEl)
                Object.assign(
                    stripEl.style,
                    styleOf(placeStyle({ ...frame, height: strip })),
                );
            if (windowEl)
                Object.assign(
                    windowEl.style,
                    styleOf(placeStyle(below(frame, strip))),
                );
        };
        const evaluate = () => {
            const answer = zoneAt({
                point,
                area: current.area,
                spaces,
                floats,
                dwelled,
                edgeReach,
                desktopReach,
            });
            if (answer.pause) {
                const far =
                    pause &&
                    Math.abs(point.x - pause.x) + Math.abs(point.y - pause.y) >
                        dwellSlop;
                if (
                    !pause ||
                    pause.id !== answer.pause ||
                    (far && dwelled !== answer.pause)
                ) {
                    window.clearTimeout(timer);
                    if (pause?.id !== answer.pause) dwelled = null;
                    const waiting = {
                        id: answer.pause,
                        x: point.x,
                        y: point.y,
                    };
                    pause = waiting;
                    timer = window.setTimeout(() => {
                        dwelled = waiting.id;
                        evaluate();
                    }, dwellMs);
                }
            } else {
                window.clearTimeout(timer);
                pause = null;
                dwelled = null;
            }
            const next = zoneKey(answer.zone);
            if (next === key) return;
            key = next;
            zone = answer.zone;
            setDrop(previewFor(zone, id, whole));
        };
        const cleanup = () => {
            window.clearTimeout(timer);
            setDrop(null);
            windowEl?.removeAttribute('data-moving');
            stripEl?.removeAttribute('data-moving');
            const settledZ = String(
                layoutRef.current?.byId.get(placement.entry.id)?.z ??
                    placement.z,
            );
            if (windowEl) windowEl.style.zIndex = settledZ;
            if (stripEl) stripEl.style.zIndex = settledZ;
            if (whole) {
                paintAt(startFrame);
            } else setGhost(null);
        };
        follow(event, {
            start: () => {
                if (whole) {
                    if (windowEl) stopGlide(windowEl);
                    if (stripEl) stopGlide(stripEl);
                    windowEl?.setAttribute('data-moving', '');
                    stripEl?.setAttribute('data-moving', '');
                    if (windowEl) windowEl.style.zIndex = String(liftedZ);
                    if (stripEl) stripEl.style.zIndex = String(liftedZ);
                } else {
                    const tab = state.windows[id];
                    flushSync(() =>
                        setGhost({
                            title: tab?.title ?? '',
                            icon: tab?.icon ?? 'document',
                            rect: startFrame,
                        }),
                    );
                }
            },
            move: (_dx, _dy, pointer) => {
                point = {
                    x: pointer.clientX - box.left,
                    y: pointer.clientY - box.top,
                };
                latestFrame = clampBounds(
                    {
                        x: point.x - grab.x,
                        y: point.y - grab.y,
                        width: floatSize.width,
                        height: floatSize.height,
                    },
                    current.area,
                );
                paintAt(latestFrame);
                evaluate();
            },
            end: () => {
                const ended = zone;
                const dropped = latestFrame;
                cleanup();
                const region = layoutRef.current?.desktop;
                let action: WindowAction | null = null;
                if (ended.kind === 'dock')
                    action = windowActions.dock(id, ended.side, {
                        target: ended.target,
                        whole,
                    });
                else if (ended.kind === 'tab')
                    action = windowActions.tab(id, ended.into, { whole });
                else if (ended.kind === 'float' && region)
                    action = windowActions.float(
                        id,
                        { x: dropped.x - region.x, y: dropped.y - region.y },
                        {
                            area: {
                                width: region.width,
                                height: region.height,
                            },
                            whole,
                        },
                    );
                if (!action) {
                    if (whole && windowEl)
                        glide(windowEl, below(dropped, strip), placement.rect);
                    return;
                }
                const moved = whole ? placement.entry.id : id;
                const landed = windowReducer(latest.current, action);
                const striped = (placeOf(landed, moved)?.tabs.length ?? 1) > 1;
                glideFrom.current.set(
                    moved,
                    striped ? below(dropped, current.area.tabs) : dropped,
                );
                flushSync(() => act.current(action));
                focusWindowElement(moved);
            },
            cancel: () => {
                const dropped = latestFrame;
                cleanup();
                if (whole && windowEl)
                    glide(windowEl, below(dropped, strip), placement.rect);
            },
        });
    };

    const startResize = (
        event: ReactPointerEvent<HTMLElement>,
        id: string,
        grip: Grip,
    ) => {
        const current = layoutRef.current;
        const placement = current?.byId.get(id);
        const element = frames.current.get(id);
        const region = current?.desktop;
        if (event.button !== 0 || !placement || !element || !region) return;
        event.preventDefault();
        const look = skinOf(placement.program.skin);
        const floor = placement.program.minSize ?? look?.minSize ?? minSize;
        const min = {
            width: Math.min(floor.width, region.width),
            height: Math.min(floor.height, region.height),
        };
        const size = { width: region.width, height: region.height };
        const startLocal = {
            ...placement.rect,
            x: placement.rect.x - region.x,
            y: placement.rect.y - region.y,
        };
        let local = startLocal;
        const paint = (rect: Rect) =>
            Object.assign(
                element.style,
                styleOf(
                    placeStyle({
                        ...rect,
                        x: rect.x + region.x,
                        y: rect.y + region.y,
                    }),
                ),
            );
        follow(event, {
            start: () => {
                stopGlide(element);
                element.setAttribute('data-moving', '');
            },
            move: (dx, dy) => {
                local = resized(grip, startLocal, dx, dy, min, size);
                paint(local);
            },
            end: () => {
                element.removeAttribute('data-moving');
                paint(startLocal);
                glideFrom.current.set(id, {
                    ...local,
                    x: local.x + region.x,
                    y: local.y + region.y,
                });
                flushSync(() =>
                    act.current(
                        windowActions.resize(id, local, {
                            minSize: min,
                            area: size,
                        }),
                    ),
                );
            },
            cancel: () => {
                element.removeAttribute('data-moving');
                paint(startLocal);
            },
        });
    };

    const startSeam = (event: ReactPointerEvent<HTMLElement>, seam: Seam) => {
        const current = layoutRef.current;
        if (event.button !== 0 || !current) return;
        const lengths = seamLengths(
            current.arrangement,
            latest.current.dock,
            seam,
        );
        if (!lengths) return;
        event.preventDefault();
        let sizes = lengths.split.sizes;
        follow(event, {
            threshold: 0,
            start: () => {
                still.current = true;
            },
            move: (dx, dy) => {
                sizes = moveSeam(
                    lengths.split,
                    seam,
                    lengths,
                    seam.axis === 'row' ? dx : dy,
                    seamFloor,
                );
                setSeamDrag({ split: lengths.split.id, sizes });
            },
            end: () => {
                flushSync(() => {
                    setSeamDrag(null);
                    act.current(
                        windowActions.resizeSplit(lengths.split.id, sizes),
                    );
                });
                still.current = false;
            },
            cancel: () => {
                flushSync(() => setSeamDrag(null));
                still.current = false;
            },
        });
    };

    const nudgeSeam = (event: KeyboardEvent<HTMLElement>, seam: Seam) => {
        const current = layoutRef.current;
        const keys: Record<string, number> =
            seam.axis === 'row'
                ? { ArrowLeft: -1, ArrowRight: 1 }
                : { ArrowUp: -1, ArrowDown: 1 };
        const step = keys[event.key];
        if (!step || !current) return;
        const lengths = seamLengths(
            current.arrangement,
            latest.current.dock,
            seam,
        );
        if (!lengths) return;
        event.preventDefault();
        still.current = true;
        const sizes = moveSeam(
            lengths.split,
            seam,
            lengths,
            step * seamStep,
            seamFloor,
        );
        flushSync(() =>
            act.current(windowActions.resizeSplit(lengths.split.id, sizes)),
        );
        still.current = false;
    };

    const startLasso = (event: ReactPointerEvent<HTMLElement>) => {
        const box = areaRef.current?.getBoundingClientRect();
        if (!box) return;
        event.preventDefault();
        event.stopPropagation();
        const x0 = event.clientX - box.left;
        const y0 = event.clientY - box.top;
        let rect: Rect = { x: x0, y: y0, width: 0, height: 0 };
        follow(event, {
            threshold: 0,
            start: () => flushSync(() => setLasso(rect)),
            move: (dx, dy) => {
                rect = {
                    x: Math.min(x0, x0 + dx),
                    y: Math.min(y0, y0 + dy),
                    width: Math.abs(dx),
                    height: Math.abs(dy),
                };
                const element = lassoRef.current;
                if (element)
                    Object.assign(element.style, styleOf(placeStyle(rect)));
            },
            end: () => {
                setLasso(null);
                const current = layoutRef.current;
                if (!current || rect.width < 8 || rect.height < 8) return;
                const { arrangement, view } = current;
                const frame = arrangement.norm.get(view);
                if (!frame) return;
                const best = bestFit(arrangement.norm, {
                    x: frame.x + rect.x / arrangement.scale.x,
                    y: frame.y + rect.y / arrangement.scale.y,
                    width: rect.width / arrangement.scale.x,
                    height: rect.height / arrangement.scale.y,
                });
                if (best) run(windowActions.zoom(best));
            },
            cancel: () => setLasso(null),
            click: () => setLasso(null),
        });
    };

    useEffect(() => {
        if (!shortcuts) return;
        const onKey = (event: globalThis.KeyboardEvent) => {
            if (event.defaultPrevented) return;
            const action = shortcutAction(event, latest.current.focusedId);
            if (!action) return;
            event.preventDefault();
            const next = windowReducer(latest.current, action).focusedId;
            act.current(action);
            focusWindowElement(next);
        };
        window.addEventListener('keydown', onKey);
        return () => window.removeEventListener('keydown', onKey);
    }, [shortcuts]);

    useEffect(() => {
        const element = areaRef.current;
        if (!element) return;
        let travelled = 0;
        let resting = 0;
        const onWheel = (event: WheelEvent) => {
            if (!event.ctrlKey || !event.altKey) return;
            event.preventDefault();
            if (event.timeStamp < resting) return;
            travelled += event.deltaY;
            if (Math.abs(travelled) < wheelStep) return;
            const current = layoutRef.current;
            const box = element.getBoundingClientRect();
            const point = {
                x: event.clientX - box.left,
                y: event.clientY - box.top,
            };
            let toward: string | undefined;
            for (const [id, rect] of current?.arrangement.rects ?? [])
                if (
                    current?.arrangement.inView.has(id) &&
                    findNode(latest.current.dock, id)?.kind !== 'split' &&
                    point.x >= rect.x &&
                    point.y >= rect.y &&
                    point.x < rect.x + rect.width &&
                    point.y < rect.y + rect.height
                )
                    toward = id;
            const action =
                travelled < 0
                    ? windowActions.zoomIn(toward)
                    : windowActions.zoomOut();
            travelled = 0;
            resting = event.timeStamp + 250;
            const next = windowReducer(latest.current, action).focusedId;
            act.current(action);
            focusWindowElement(next);
        };
        element.addEventListener('wheel', onWheel, { passive: false });
        return () => element.removeEventListener('wheel', onWheel);
    }, []);

    const placementFor = (id: string | null) =>
        id ? layout?.byId.get(id) : undefined;

    const windowMenu = (id: string, whole: boolean): MenuEntry[] => {
        const placement = placementFor(id);
        const entry = state.windows[id];
        if (!placement || !entry) return [];
        const { place } = placement;
        const region = desktopSize();
        const alone = whole || place.tabs.length === 1;
        return [
            {
                id: 'dock',
                label: 'Dock',
                items: sides.map((side) => ({
                    id: `dock-${side}`,
                    label: sideLabels[side],
                    onSelect: () =>
                        run(windowActions.dock(id, side, { whole })),
                })),
            },
            {
                id: 'float',
                label: 'Float on the Desktop',
                disabled: place.kind === 'float' && alone,
                onSelect: () =>
                    run(
                        windowActions.float(
                            id,
                            { x: entry.x, y: entry.y },
                            { area: region, whole },
                        ),
                    ),
            },
            {
                id: 'frame',
                label: placement.filled ? 'Back' : 'On Its Own',
                shortcut: shortcutLabels.frame,
                onSelect: () => run(windowActions.frame(id)),
            },
        ];
    };

    const openSystemMenu = (
        event: MouseEvent<Element>,
        id: string,
        whole: boolean,
    ) => {
        setSystemFor({ id, whole });
        system.onContextMenu(event);
    };

    const systemItems = (): MenuEntry[] => {
        const placement = placementFor(systemFor?.id ?? null);
        if (!placement || !systemFor) return [];
        const { id, whole } = systemFor;
        const maximisable = canMaximise(placement.program);
        const maximised = placement.maximised || placement.filled;
        return [
            {
                id: 'restore',
                label: 'Restore',
                disabled: !maximised,
                onSelect: () => run(windowActions.restore(id)),
            },
            {
                id: 'minimise',
                label: 'Minimise',
                onSelect: () => minimise(id, true),
            },
            {
                id: 'maximise',
                label: 'Maximise',
                disabled: !maximisable || maximised,
                onSelect: () => run(windowActions.maximise(id)),
            },
            { type: 'separator', id: 'dock-separator' },
            ...windowMenu(id, whole),
            { type: 'separator', id: 'close-separator' },
            {
                id: 'close',
                label: 'Close',
                tone: 'danger',
                onSelect: () => close(id),
            },
        ];
    };

    const arrangement = layout?.arrangement;
    const view = layout?.view;
    const desktop = layout?.desktop;
    const desktopShown =
        desktop &&
        !arrangement?.tiles.has(desktopNodeId) &&
        !arrangement?.covered.has(desktopNodeId);
    const desktopFramed =
        view === desktopNodeId && state.dock.id !== desktopNodeId;

    const tiles: ReactNode[] = [];
    for (const node of arrangement?.tiles ?? []) {
        const rect = arrangement?.rects.get(node);
        const found = findNode(state.dock, node);
        if (!rect || !found) continue;
        const zoomIn = () => run(windowActions.zoom(node));
        if (found.kind === 'desktop') {
            tiles.push(
                <DockTile
                    key={node}
                    rect={rect}
                    label="Desktop"
                    icon={renderIcon('computer', 32)}
                    onSelect={zoomIn}
                    onOpen={zoomIn}
                />,
            );
            continue;
        }
        if (found.kind === 'tabs') {
            const active =
                state.windows[found.active] ??
                state.windows[found.tabs[0] ?? ''];
            tiles.push(
                <DockTile
                    key={node}
                    rect={rect}
                    label={active?.title ?? 'Window'}
                    icon={renderIcon(active?.icon ?? 'document', 32)}
                    onSelect={() =>
                        active && run(windowActions.focus(active.id))
                    }
                    onOpen={zoomIn}
                />,
            );
            continue;
        }
        const inside = leaves(found).flatMap((leaf) => {
            const leafRect = arrangement?.rects.get(leaf.id);
            const active = state.windows[leaf.active];
            return leafRect && active
                ? [
                      {
                          key: leaf.id,
                          rect: leafRect,
                          icon: renderIcon(active.icon, 16),
                          title: active.title,
                      },
                  ]
                : [];
        });
        const hasDesktop = findNode(found, desktopNodeId);
        const desktopRect = hasDesktop && arrangement?.rects.get(desktopNodeId);
        if (desktopRect)
            inside.push({
                key: desktopNodeId,
                rect: desktopRect,
                icon: renderIcon('computer', 16),
                title: 'Desktop',
            });
        tiles.push(
            <DockTile
                key={node}
                rect={rect}
                label={inside.map((entry) => entry.title).join(', ')}
                icon={null}
                splits={inside}
                onSelect={zoomIn}
                onOpen={zoomIn}
            />,
        );
    }

    const savedViews = Object.entries(state.views).sort(([a], [b]) =>
        a.localeCompare(b),
    );
    const views = savedViews.length > 0 && (
        // biome-ignore lint/a11y/useSemanticElements: a fieldset would break the taskbar's flex row
        <div role="group" aria-label="Saved views" className="ui-desktop-views">
            {savedViews.map(([slot, saved]) => (
                <button
                    key={slot}
                    type="button"
                    className="ui-desktop-view"
                    aria-pressed={saved === state.view}
                    aria-label={`View ${slot}`}
                    title={`View ${slot} (Ctrl+Alt+${slot})`}
                    onClick={() => run(windowActions.showView(Number(slot)))}
                >
                    {slot}
                </button>
            ))}
        </div>
    );

    return (
        <div
            className={className ? `ui-desktop ${className}` : 'ui-desktop'}
            {...rest}
        >
            {wallpaper && (
                <div className="ui-desktop-wallpaper">{wallpaper}</div>
            )}
            <div
                ref={areaRef}
                className="ui-desktop-area"
                onPointerDownCapture={(event) => {
                    if (
                        event.button === 0 &&
                        event.shiftKey &&
                        (event.metaKey || event.ctrlKey)
                    )
                        startLasso(event);
                }}
            >
                {desktopShown && (
                    // biome-ignore lint/a11y/noStaticElementInteractions: right-clicking the bare desktop opens its menu and double-clicking frames it; its items are reachable elsewhere too
                    <div
                        ref={regionRef}
                        className="ui-desktop-region"
                        data-away={
                            arrangement?.inView.has(desktopNodeId)
                                ? undefined
                                : ''
                        }
                        style={placeStyle(desktop)}
                        onContextMenu={(event) => {
                            const bare =
                                event.target === regionRef.current ||
                                event.target === iconsRef.current;
                            if (desktopMenu && bare) menu.onContextMenu(event);
                        }}
                        onDoubleClick={(event) => {
                            const bare =
                                event.target === regionRef.current ||
                                event.target === iconsRef.current;
                            if (!bare || state.dock.id === desktopNodeId)
                                return;
                            run(
                                desktopFramed
                                    ? state.back.length
                                        ? windowActions.back()
                                        : windowActions.zoom(null)
                                    : windowActions.zoom(desktopNodeId),
                            );
                        }}
                    >
                        {icons && (
                            <div ref={iconsRef} className="ui-desktop-icons">
                                {icons}
                            </div>
                        )}
                    </div>
                )}
                {tiles}
                {layout?.placements.map((placement) => (
                    <DesktopWindow
                        key={placement.entry.id}
                        placement={placement}
                        focused={state.focusedId === placement.entry.id}
                        renderIcon={renderIcon}
                        frameRef={frameRef}
                        onAction={onAction}
                        onFocusIn={onFocusIn}
                        onTitleDown={(event, id) => startDrag(event, id, true)}
                        onGripDown={startResize}
                        onMinimise={(id) => minimise(id, true)}
                        onClose={close}
                        onSystemMenu={openSystemMenu}
                    />
                ))}
                {layout?.placements
                    .filter(
                        (placement) =>
                            placement.striped &&
                            placement.place.active === placement.entry.id &&
                            !placement.hidden,
                    )
                    .map((placement) => (
                        <TabStrip
                            key={`strip:${placement.frameKey}`}
                            placement={placement}
                            windows={state.windows}
                            focused={placement.place.tabs.includes(
                                state.focusedId ?? '',
                            )}
                            renderIcon={renderIcon}
                            stripRef={stripRef}
                            onSelect={(id) => run(windowActions.focus(id))}
                            onTabDown={startDrag}
                            onMenu={openSystemMenu}
                        />
                    ))}
                {arrangement?.seams.map((seam) => {
                    const lengths = seamLengths(arrangement, dock, seam);
                    const total = lengths ? lengths.before + lengths.after : 0;
                    return (
                        // biome-ignore lint/a11y/useSemanticElements: a focusable splitter is a separator role, not an hr
                        <div
                            key={`${seam.split}:${seam.before}`}
                            role="separator"
                            tabIndex={0}
                            aria-label="Resize"
                            aria-orientation={
                                seam.axis === 'row' ? 'vertical' : 'horizontal'
                            }
                            aria-valuemin={0}
                            aria-valuemax={100}
                            aria-valuenow={
                                lengths && total > 0
                                    ? Math.round((lengths.before / total) * 100)
                                    : 50
                            }
                            className="ui-desktop-seam"
                            data-axis={seam.axis}
                            style={placeStyle(seam.rect)}
                            onPointerDown={(event) => startSeam(event, seam)}
                            onKeyDown={(event) => nudgeSeam(event, seam)}
                        />
                    );
                })}
                {drop && (
                    <div
                        className="ui-desktop-drop"
                        data-zone={drop.kind}
                        aria-hidden="true"
                        style={placeStyle(drop.rect)}
                    />
                )}
                {ghost && (
                    <div
                        ref={ghostRef}
                        className="ui-desktop-ghost"
                        aria-hidden="true"
                        style={placeStyle(ghost.rect)}
                    >
                        <span className="ui-desktop-ghost-bar">
                            {renderIcon(ghost.icon, 16)}
                            <span className="ui-desktop-ghost-title">
                                {ghost.title}
                            </span>
                        </span>
                    </div>
                )}
                {lasso && (
                    <div
                        ref={lassoRef}
                        className="ui-desktop-lasso"
                        aria-hidden="true"
                        style={placeStyle(lasso)}
                    />
                )}
            </div>
            <Taskbar
                className="ui-desktop-taskbar"
                start={
                    start ?? (
                        <StartButton
                            open={state.startMenuOpen}
                            title="Start"
                            onClick={() => onAction(windowActions.startMenu())}
                        />
                    )
                }
                tray={
                    views ? (
                        <>
                            {views}
                            {tray}
                        </>
                    ) : (
                        tray
                    )
                }
            >
                {Object.values(state.windows).map((entry) => {
                    const placement = layout?.byId.get(entry.id);
                    const program = placement?.program ?? programOf(entry);
                    if (!program) return null;
                    const maximisable = canMaximise(program);
                    const maximised = Boolean(
                        placement && (placement.maximised || placement.filled),
                    );
                    return (
                        <TaskbarButton
                            key={entry.id}
                            taskId={entry.id}
                            label={entry.title}
                            title={entry.title}
                            icon={renderIcon(entry.icon, 16)}
                            active={
                                !entry.minimized && state.focusedId === entry.id
                            }
                            minimised={entry.minimized}
                            maximised={maximisable && maximised}
                            menuItems={windowMenu(entry.id, false)}
                            onClick={() => activate(entry)}
                            onRestore={() =>
                                entry.minimized
                                    ? unminimise(
                                          entry.id,
                                          windowActions.restore(entry.id),
                                      )
                                    : run(windowActions.restore(entry.id))
                            }
                            onMinimise={() => minimise(entry.id, false)}
                            onMaximise={
                                maximisable
                                    ? () =>
                                          entry.minimized
                                              ? unminimise(
                                                    entry.id,
                                                    windowActions.maximise(
                                                        entry.id,
                                                    ),
                                                )
                                              : run(
                                                    windowActions.maximise(
                                                        entry.id,
                                                    ),
                                                )
                                    : undefined
                            }
                            onClose={() => close(entry.id)}
                        />
                    );
                })}
            </Taskbar>
            {desktopMenu && (
                <ContextMenu
                    {...menu.menuProps}
                    items={desktopMenu}
                    label="Desktop"
                />
            )}
            {systemFor && (
                <ContextMenu
                    {...system.menuProps}
                    items={systemItems()}
                    label={state.windows[systemFor.id]?.title ?? 'Window'}
                />
            )}
            {state.startMenuOpen && startMenu && (
                <div className="ui-desktop-start-menu">{startMenu}</div>
            )}
            {children}
        </div>
    );
}
