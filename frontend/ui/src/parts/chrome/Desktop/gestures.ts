import type { PointerEvent as ReactPointerEvent } from 'react';
import type { DockSide, Rect } from '../WindowManager/dock';
import type { WindowSize } from '../WindowManager/WindowManager';

export const dragThreshold = 4;

export type Follow = {
    threshold?: number;
    start?: () => void;
    move: (dx: number, dy: number, pointer: PointerEvent) => void;
    end: (pointer: PointerEvent) => void;
    click?: () => void;
    cancel?: () => void;
};

export function follow(event: ReactPointerEvent<Element>, handlers: Follow) {
    const target = event.target instanceof Element ? event.target : null;
    const { pointerId, clientX, clientY } = event;
    const threshold = handlers.threshold ?? dragThreshold;
    let moved = false;
    let raf = 0;
    let last: PointerEvent | null = null;
    const begin = () => {
        moved = true;
        try {
            target?.setPointerCapture(pointerId);
        } catch {}
        handlers.start?.();
    };
    const flush = () => {
        raf = 0;
        if (last)
            handlers.move(last.clientX - clientX, last.clientY - clientY, last);
    };
    const onMove = (pointer: PointerEvent) => {
        if (pointer.pointerId !== pointerId) return;
        const dx = pointer.clientX - clientX;
        const dy = pointer.clientY - clientY;
        if (!moved && Math.abs(dx) + Math.abs(dy) < threshold) return;
        if (!moved) begin();
        last = pointer;
        if (!raf) raf = requestAnimationFrame(flush);
    };
    const stop = () => {
        window.removeEventListener('pointermove', onMove);
        window.removeEventListener('pointerup', onUp);
        window.removeEventListener('pointercancel', onCancel);
        window.removeEventListener('keydown', onKey, true);
        cancelAnimationFrame(raf);
        raf = 0;
        if (target?.hasPointerCapture(pointerId))
            target.releasePointerCapture(pointerId);
    };
    const onUp = (pointer: PointerEvent) => {
        if (pointer.pointerId !== pointerId) return;
        stop();
        if (!moved) {
            handlers.click?.();
            return;
        }
        handlers.move(
            pointer.clientX - clientX,
            pointer.clientY - clientY,
            pointer,
        );
        handlers.end(pointer);
    };
    const onCancel = () => {
        stop();
        if (moved) handlers.cancel?.();
    };
    const onKey = (key: KeyboardEvent) => {
        if (key.key !== 'Escape' || !moved) return;
        key.preventDefault();
        key.stopPropagation();
        onCancel();
    };
    window.addEventListener('pointermove', onMove);
    window.addEventListener('pointerup', onUp);
    window.addEventListener('pointercancel', onCancel);
    window.addEventListener('keydown', onKey, true);
    if (threshold <= 0) begin();
}

export type Grip = 'n' | 's' | 'e' | 'w' | 'ne' | 'nw' | 'se' | 'sw';

export const grips: readonly Grip[] = [
    'n',
    's',
    'e',
    'w',
    'ne',
    'nw',
    'se',
    'sw',
];

export function resized(
    grip: Grip,
    start: Rect,
    dx: number,
    dy: number,
    min: WindowSize,
    area: WindowSize | undefined,
): Rect {
    let { x, y, width, height } = start;
    if (grip.includes('e')) width = Math.max(min.width, start.width + dx);
    if (grip.includes('s')) height = Math.max(min.height, start.height + dy);
    if (grip.includes('w')) {
        width = Math.max(min.width, start.width - dx);
        x = start.x + start.width - width;
    }
    if (grip.includes('n')) {
        height = Math.max(min.height, start.height - dy);
        y = start.y + start.height - height;
    }
    if (area) {
        if (x < 0) {
            width += x;
            x = 0;
        }
        if (y < 0) {
            height += y;
            y = 0;
        }
        width = Math.min(width, area.width - x);
        height = Math.min(height, area.height - y);
    }
    return { x, y, width, height };
}

export type DropZone =
    | { kind: 'dock'; side: DockSide; target?: string }
    | { kind: 'tab'; into: string; frame: Rect }
    | { kind: 'float' }
    | { kind: 'none' };

export type DropSpace = {
    node: string;
    rect: Rect;
    desktop: boolean;
    active?: string;
    own: boolean;
};

export type DropFloat = {
    host: string;
    active: string;
    rect: Rect;
    z: number;
    own: boolean;
};

export type DropQuery = {
    point: { x: number; y: number };
    area: WindowSize;
    spaces: readonly DropSpace[];
    floats: readonly DropFloat[];
    dwelled: string | null;
    edgeReach: number;
    desktopReach: number;
};

const band = 0.25;

const inside = (rect: Rect, point: { x: number; y: number }) =>
    point.x >= rect.x &&
    point.y >= rect.y &&
    point.x < rect.x + rect.width &&
    point.y < rect.y + rect.height;

const middle = (rect: Rect, point: { x: number; y: number }) =>
    point.x >= rect.x + rect.width * band &&
    point.x <= rect.x + rect.width * (1 - band) &&
    point.y >= rect.y + rect.height * band &&
    point.y <= rect.y + rect.height * (1 - band);

function nearestSide(
    rect: Rect,
    point: { x: number; y: number },
    reach: (side: DockSide) => number,
): DockSide | null {
    const distances: [DockSide, number][] = [
        ['left', point.x - rect.x],
        ['right', rect.x + rect.width - point.x],
        ['top', point.y - rect.y],
        ['bottom', rect.y + rect.height - point.y],
    ];
    let best: DockSide | null = null;
    let score = Infinity;
    for (const [side, distance] of distances) {
        const limit = reach(side);
        if (distance > limit || limit <= 0) continue;
        const relative = distance / limit;
        if (relative < score) {
            best = side;
            score = relative;
        }
    }
    return best;
}

export type DropAnswer = { zone: DropZone; pause: string | null };

export function zoneAt({
    point,
    area,
    spaces,
    floats,
    dwelled,
    edgeReach,
    desktopReach,
}: DropQuery): DropAnswer {
    const screen = { x: 0, y: 0, ...area };
    const edge = nearestSide(screen, point, () => edgeReach);
    if (edge) return { zone: { kind: 'dock', side: edge }, pause: null };

    let top: DropFloat | undefined;
    for (const entry of floats)
        if (
            !entry.own &&
            inside(entry.rect, point) &&
            (!top || entry.z > top.z)
        )
            top = entry;
    if (top) {
        if (!middle(top.rect, point))
            return { zone: { kind: 'float' }, pause: null };
        return dwelled === top.host
            ? {
                  zone: { kind: 'tab', into: top.active, frame: top.rect },
                  pause: top.host,
              }
            : { zone: { kind: 'float' }, pause: top.host };
    }

    for (const space of spaces) {
        if (!inside(space.rect, point)) continue;
        if (space.desktop) {
            const side = nearestSide(space.rect, point, (s) =>
                touches(space.rect, area, s) ? 0 : desktopReach,
            );
            if (side)
                return {
                    zone: { kind: 'dock', side, target: space.node },
                    pause: null,
                };
            return { zone: { kind: 'float' }, pause: null };
        }
        if (space.own) return { zone: { kind: 'none' }, pause: null };
        const side = nearestSide(space.rect, point, (s) =>
            s === 'left' || s === 'right'
                ? space.rect.width * band
                : space.rect.height * band,
        );
        if (side)
            return {
                zone: { kind: 'dock', side, target: space.node },
                pause: null,
            };
        if (!space.active) return { zone: { kind: 'none' }, pause: null };
        return dwelled === space.node
            ? {
                  zone: { kind: 'tab', into: space.active, frame: space.rect },
                  pause: space.node,
              }
            : { zone: { kind: 'none' }, pause: space.node };
    }
    return { zone: { kind: 'none' }, pause: null };
}

function touches(rect: Rect, area: WindowSize, side: DockSide) {
    if (side === 'left') return rect.x <= 0;
    if (side === 'top') return rect.y <= 0;
    if (side === 'right') return rect.x + rect.width >= area.width;
    return rect.y + rect.height >= area.height;
}

export const zoneKey = (zone: DropZone) =>
    zone.kind === 'dock'
        ? `dock:${zone.side}:${zone.target ?? ''}`
        : zone.kind === 'tab'
          ? `tab:${zone.into}`
          : zone.kind;
