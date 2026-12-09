import type {
    KeyboardEvent,
    MouseEvent,
    ReactNode,
    PointerEvent as ReactPointerEvent,
} from 'react';
import type { IconSize } from '../../icons';
import type { ManagedWindow } from '../WindowManager/WindowManager';
import { type Placement, placeStyle, windowDomId } from './layout';

export type TabStripProps = {
    placement: Placement;
    windows: Record<string, ManagedWindow>;
    focused: boolean;
    renderIcon: (icon: string, size: IconSize) => ReactNode;
    stripRef: (key: string, element: HTMLDivElement | null) => void;
    onSelect: (id: string) => void;
    onTabDown: (
        event: ReactPointerEvent<HTMLElement>,
        id: string,
        whole: boolean,
    ) => void;
    onMenu: (event: MouseEvent<Element>, id: string, whole: boolean) => void;
};

export function TabStrip({
    placement,
    windows,
    focused,
    renderIcon,
    stripRef,
    onSelect,
    onTabDown,
    onMenu,
}: TabStripProps) {
    const { place, frame, frameKey } = placement;
    const strip = { ...frame, height: frame.height - placement.rect.height };
    const move = (event: KeyboardEvent<HTMLDivElement>) => {
        const step =
            event.key === 'ArrowRight' ? 1 : event.key === 'ArrowLeft' ? -1 : 0;
        if (!step) return;
        event.preventDefault();
        const list = event.currentTarget;
        const at = place.tabs.indexOf(place.active);
        const next =
            place.tabs[(at + step + place.tabs.length) % place.tabs.length];
        if (!next) return;
        onSelect(next);
        requestAnimationFrame(() =>
            list
                .querySelector<HTMLElement>(`[data-tab="${CSS.escape(next)}"]`)
                ?.focus(),
        );
    };
    return (
        <div
            ref={(element) => stripRef(frameKey, element)}
            className="ui-desktop-tabs"
            data-inactive={focused ? undefined : ''}
            data-away={placement.away ? '' : undefined}
            inert={placement.away || undefined}
            style={placeStyle(strip, placement.z)}
            onPointerDown={(event) => {
                if (event.target === event.currentTarget)
                    onTabDown(event, place.active, true);
            }}
        >
            <div
                role="tablist"
                aria-label="Tabs"
                className="ui-desktop-tablist"
                onKeyDown={move}
            >
                {place.tabs.map((id) => {
                    const tab = windows[id];
                    if (!tab) return null;
                    const selected = id === place.active;
                    return (
                        <button
                            key={id}
                            type="button"
                            role="tab"
                            className="ui-desktop-tab"
                            data-tab={id}
                            aria-selected={selected}
                            aria-controls={windowDomId(id)}
                            tabIndex={selected ? 0 : -1}
                            title={tab.title}
                            onPointerDown={(event) =>
                                onTabDown(event, id, false)
                            }
                            onClick={() => onSelect(id)}
                            onContextMenu={(event) => {
                                event.preventDefault();
                                onMenu(event, id, false);
                            }}
                        >
                            <span
                                className="ui-desktop-tab-icon"
                                aria-hidden="true"
                            >
                                {renderIcon(tab.icon, 16)}
                            </span>
                            <span className="ui-desktop-tab-label">
                                {tab.title}
                            </span>
                        </button>
                    );
                })}
            </div>
        </div>
    );
}
