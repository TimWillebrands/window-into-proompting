import {
    type WindowAction,
    windowActions,
} from '../WindowManager/WindowManager';

export type ShortcutKey = Pick<
    KeyboardEvent,
    'code' | 'ctrlKey' | 'altKey' | 'shiftKey' | 'metaKey'
> & { getModifierState?: (key: string) => boolean };

export function shortcutAction(
    key: ShortcutKey,
    focusedId: string | null,
): WindowAction | null {
    if (!key.ctrlKey || !key.altKey || key.metaKey) return null;
    if (key.getModifierState?.('AltGraph')) return null;
    const digit = /^Digit([1-9])$/.exec(key.code)?.[1];
    if (digit)
        return key.shiftKey
            ? windowActions.saveView(Number(digit))
            : windowActions.showView(Number(digit));
    switch (key.code) {
        case 'Space':
            return key.shiftKey ? null : windowActions.zoom(null);
        case 'ArrowUp':
            return key.shiftKey
                ? windowActions.neighbour('top')
                : windowActions.zoomOut();
        case 'ArrowDown':
            return key.shiftKey
                ? windowActions.neighbour('bottom')
                : windowActions.zoomIn();
        case 'ArrowLeft':
            return key.shiftKey ? null : windowActions.neighbour('left');
        case 'ArrowRight':
            return key.shiftKey ? null : windowActions.neighbour('right');
        case 'BracketLeft':
            return key.shiftKey ? null : windowActions.back();
        case 'BracketRight':
            return key.shiftKey ? null : windowActions.forward();
        case 'Enter':
        case 'NumpadEnter':
            return focusedId && !key.shiftKey
                ? windowActions.frame(focusedId)
                : null;
        case 'KeyD':
            return key.shiftKey ? null : windowActions.toggleDesktop();
        default:
            return null;
    }
}

export const shortcutLabels = {
    everything: 'Ctrl+Alt+Space',
    out: 'Ctrl+Alt+Up',
    in: 'Ctrl+Alt+Down',
    frame: 'Ctrl+Alt+Enter',
    desktop: 'Ctrl+Alt+D',
    back: 'Ctrl+Alt+[',
    forward: 'Ctrl+Alt+]',
} as const;
