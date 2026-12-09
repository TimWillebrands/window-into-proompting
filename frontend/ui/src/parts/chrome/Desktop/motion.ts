import type { Rect } from '../WindowManager/dock';

const glideId = 'ui-desktop-glide';

const milliseconds = (value: string) => {
    const number = Number.parseFloat(value);
    if (!Number.isFinite(number)) return 0;
    return value.trim().endsWith('ms') ? number : number * 1000;
};

const reduced = (element: Element) =>
    Boolean(element.closest('[data-ui-reduce-motion]')) ||
    (typeof matchMedia === 'function' &&
        matchMedia('(prefers-reduced-motion: reduce)').matches);

export const sameRect = (a: Rect, b: Rect) =>
    a.x === b.x && a.y === b.y && a.width === b.width && a.height === b.height;

export function stopGlide(element: HTMLElement) {
    for (const animation of element.getAnimations())
        if (animation.id === glideId) animation.cancel();
}

export function glide(element: HTMLElement, from: Rect, to: Rect) {
    if (typeof element.animate !== 'function' || sameRect(from, to)) return;
    if (to.width <= 0 || to.height <= 0) return;
    stopGlide(element);
    const style = getComputedStyle(element);
    const duration = milliseconds(style.getPropertyValue('--ui-dur-move'));
    if (duration <= 0) return;
    const easing = style.getPropertyValue('--ui-ease-out').trim() || 'ease-out';
    const keyframes = reduced(element)
        ? [{ opacity: 0.6 }, { opacity: 1 }]
        : [
              {
                  transform: `translate(${from.x}px, ${from.y}px) scale(${from.width / to.width}, ${from.height / to.height})`,
              },
              { transform: `translate(${to.x}px, ${to.y}px)` },
          ];
    const animation = element.animate(keyframes, { duration, easing });
    animation.id = glideId;
}
