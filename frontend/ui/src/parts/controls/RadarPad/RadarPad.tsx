import {
    type ComponentPropsWithRef,
    type CSSProperties,
    type KeyboardEvent,
    type PointerEvent,
    useRef,
    useState,
} from 'react';

export type RadarPadStat = { id: string; label: string; value: number };

export type RadarPadMark = {
    id: string;
    stat: string;
    value: number;
    label: string;
};

export type RadarPadProps = Omit<
    ComponentPropsWithRef<'div'>,
    'children' | 'onChange'
> & {
    label: string;
    stats: ReadonlyArray<RadarPadStat>;
    max?: number;
    step?: number;
    floor?: number;
    first?: string | null;
    second?: string | null;
    firstLabel?: string;
    secondLabel?: string;
    outline?: Readonly<Record<string, number>> | null;
    marks?: ReadonlyArray<RadarPadMark>;
    onChange?: (id: string, value: number) => void;
    disabled?: boolean;
};

const WIDTH = 284;
const HEIGHT = 240;
const CX = WIDTH / 2;
const CY = HEIGHT / 2;
const REACH = 76;
const CORE = 18;
const CLEAR = 12;
const ASIDE = 13;
const RINGS = [1, 0.75, 0.5, 0.25, 0];

type Spoke = { ux: number; uy: number };

const spoke = (index: number, count: number): Spoke => {
    const angle = -Math.PI / 2 + (index * 2 * Math.PI) / count;
    return { ux: Math.cos(angle), uy: Math.sin(angle) };
};

const at = ({ ux, uy }: Spoke, share: number) => {
    const reach = CORE + (REACH - CORE) * Math.min(1, Math.max(0, share));
    return { x: CX + ux * reach, y: CY + uy * reach };
};

const side = ({ ux, uy }: Spoke) =>
    Math.abs(ux) < 0.3 ? (uy < 0 ? 'top' : 'bottom') : ux > 0 ? 'end' : 'start';

const capAt = (line: Spoke) => {
    const tip = at(line, 1);
    const where = side(line);
    if (where === 'top') return { left: tip.x, top: tip.y - CLEAR };
    if (where === 'bottom') return { left: tip.x, top: tip.y + CLEAR };
    return {
        left: tip.x + (where === 'end' ? CLEAR : -CLEAR),
        top: tip.y,
    };
};

const outlineOf = (points: ReadonlyArray<{ x: number; y: number }>) =>
    points.map((point) => `${point.x},${point.y}`).join(' ');

export function RadarPad({
    label,
    stats,
    max = 100,
    step = 5,
    floor,
    first = null,
    second = null,
    firstLabel = 'first',
    secondLabel = 'second',
    outline,
    marks,
    onChange,
    disabled = false,
    className,
    style,
    onKeyDown,
    ...rest
}: RadarPadProps) {
    const root = useRef<HTMLDivElement>(null);
    const [active, setActive] = useState<string | null>(null);
    const top = max > 0 ? max : 100;
    const stride = step > 0 ? step : 1;
    const leap = Math.max(stride, top / 10);
    const ids = stats.map((stat) => stat.id);
    const lines = stats.map((_, index) => spoke(index, stats.length));
    const stop =
        active !== null && ids.includes(active)
            ? active
            : first !== null && ids.includes(first)
              ? first
              : ids[0];

    const held = (value: number) =>
        Math.min(top, Math.max(0, Number.isFinite(value) ? value : 0));
    const share = (value: number) => held(value) / top;
    const now = (id: string) =>
        held(stats.find((stat) => stat.id === id)?.value ?? 0);

    const set = (id: string, value: number) => {
        const next = held(value);
        if (next !== now(id)) onChange?.(id, next);
    };

    const handle = (id: string | undefined) =>
        id === undefined
            ? null
            : (Array.from(
                  root.current?.querySelectorAll<HTMLElement>('[data-stat]') ??
                      [],
              ).find((item) => item.dataset.stat === id) ?? null);

    const pointed = (id: string, event: PointerEvent<Element>) => {
        const box = root.current?.getBoundingClientRect();
        const line = lines[ids.indexOf(id)];
        if (!box || !line || box.width === 0) return;
        const scale = box.width / WIDTH;
        const x = (event.clientX - box.left) / scale - CX;
        const y = (event.clientY - box.top) / scale - CY;
        const along = (x * line.ux + y * line.uy - CORE) / (REACH - CORE);
        set(id, Math.round((along * top) / stride) * stride);
    };

    const grab = (id: string, jump: boolean) => ({
        onPointerDown: (event: PointerEvent<Element>) => {
            if (disabled || event.button !== 0) return;
            event.currentTarget.setPointerCapture(event.pointerId);
            if (!jump) return;
            event.preventDefault();
            handle(id)?.focus();
            pointed(id, event);
        },
        onPointerMove: (event: PointerEvent<Element>) => {
            if (disabled) return;
            if (event.currentTarget.hasPointerCapture(event.pointerId))
                pointed(id, event);
        },
        onPointerUp: (event: PointerEvent<Element>) => {
            if (event.currentTarget.hasPointerCapture(event.pointerId))
                event.currentTarget.releasePointerCapture(event.pointerId);
        },
    });

    const handleKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
        onKeyDown?.(event);
        if (event.defaultPrevented || disabled) return;
        const from = (event.target as HTMLElement).dataset.stat;
        if (from === undefined) return;
        const value = now(from);
        const turn =
            event.key === 'ArrowRight' ? 1 : event.key === 'ArrowLeft' ? -1 : 0;
        const next =
            event.key === 'ArrowUp'
                ? Math.floor(value / stride) * stride + stride
                : event.key === 'ArrowDown'
                  ? Math.ceil(value / stride) * stride - stride
                  : event.key === 'PageUp'
                    ? value + leap
                    : event.key === 'PageDown'
                      ? value - leap
                      : event.key === 'Home'
                        ? top
                        : event.key === 'End'
                          ? 0
                          : null;
        if (turn === 0 && next === null) return;
        event.preventDefault();
        if (next !== null) return set(from, next);
        handle(
            ids[(ids.indexOf(from) + turn + ids.length) % ids.length],
        )?.focus();
    };

    const order = (id: string) => (id === first ? 1 : id === second ? 2 : 0);
    const said = (id: string) =>
        id === first ? firstLabel : id === second ? secondLabel : null;

    const groups = new Map<string, RadarPadMark[]>();
    for (const mark of marks ?? []) {
        if (!ids.includes(mark.stat)) continue;
        const key = `${mark.stat}:${held(mark.value)}`;
        const group = groups.get(key);
        if (group) group.push(mark);
        else groups.set(key, [mark]);
    }

    return (
        // biome-ignore lint/a11y/useSemanticElements: a pad is a set of sliders, not a form fieldset
        <div
            ref={root}
            role="group"
            aria-label={label}
            className={className ? `ui-radar-pad ${className}` : 'ui-radar-pad'}
            data-disabled={disabled ? '' : undefined}
            style={
                {
                    ...style,
                    '--ui-radar-pad-width': `${WIDTH}px`,
                    '--ui-radar-pad-height': `${HEIGHT}px`,
                } as CSSProperties
            }
            onKeyDown={handleKeyDown}
            {...rest}
        >
            <span className="ui-radar-pad-field" aria-hidden="true" />
            <svg
                className="ui-radar-pad-web"
                viewBox={`0 0 ${WIDTH} ${HEIGHT}`}
                width={WIDTH}
                height={HEIGHT}
                aria-hidden="true"
            >
                {RINGS.map((ring) => (
                    <polygon
                        key={ring}
                        className="ui-radar-pad-ring"
                        data-ring={ring === 1 ? 'outer' : undefined}
                        points={outlineOf(lines.map((line) => at(line, ring)))}
                    />
                ))}
                {stats.map((stat, index) => {
                    const from = at(lines[index], 0);
                    const to = at(lines[index], 1);
                    return (
                        <line
                            key={stat.id}
                            className="ui-radar-pad-spoke"
                            data-order={order(stat.id) || undefined}
                            x1={from.x}
                            y1={from.y}
                            x2={to.x}
                            y2={to.y}
                        />
                    );
                })}
                {floor !== undefined && (
                    <polygon
                        className="ui-radar-pad-floor"
                        points={outlineOf(
                            lines.map((line) => at(line, share(floor))),
                        )}
                    />
                )}
                <polygon
                    className="ui-radar-pad-shape"
                    points={outlineOf(
                        stats.map((stat, index) =>
                            at(lines[index], share(stat.value)),
                        ),
                    )}
                />
                {outline && (
                    <polygon
                        className="ui-radar-pad-outline"
                        points={outlineOf(
                            stats.map((stat, index) =>
                                at(lines[index], share(outline[stat.id] ?? 0)),
                            ),
                        )}
                    />
                )}
                {stats.map((stat, index) => {
                    const from = at(lines[index], 0);
                    const to = at(lines[index], 1);
                    return (
                        <line
                            key={stat.id}
                            className="ui-radar-pad-track"
                            data-track={stat.id}
                            x1={from.x}
                            y1={from.y}
                            x2={to.x}
                            y2={to.y}
                            {...grab(stat.id, true)}
                        />
                    );
                })}
            </svg>
            {Array.from(groups.values(), (group) => {
                const mark = group[0];
                const line = lines[ids.indexOf(mark.stat)];
                const point = at(line, share(mark.value));
                const names = group.map((item) => item.label).join(', ');
                return (
                    <span
                        key={mark.id}
                        className="ui-radar-pad-mark"
                        role="img"
                        aria-label={names}
                        title={names}
                        style={{
                            left: point.x - line.uy * ASIDE,
                            top: point.y + line.ux * ASIDE,
                        }}
                    >
                        {group.length > 1 ? group.length : null}
                    </span>
                );
            })}
            {stats.map((stat, index) => {
                const lit = order(stat.id);
                const word = said(stat.id);
                return (
                    <span
                        key={stat.id}
                        className="ui-radar-pad-cap"
                        data-side={side(lines[index])}
                        data-order={lit || undefined}
                        aria-hidden="true"
                        style={capAt(lines[index])}
                    >
                        <span className="ui-radar-pad-name">{stat.label}</span>
                        <span className="ui-radar-pad-value">
                            {held(stat.value)}
                            {word && (
                                <span className="ui-radar-pad-said">
                                    {word}
                                </span>
                            )}
                        </span>
                    </span>
                );
            })}
            {stats.map((stat, index) => {
                const lit = order(stat.id);
                const word = said(stat.id);
                const point = at(lines[index], share(stat.value));
                return (
                    <button
                        key={stat.id}
                        type="button"
                        role="slider"
                        aria-label={
                            word ? `${stat.label} (${word})` : stat.label
                        }
                        aria-valuemin={0}
                        aria-valuemax={top}
                        aria-valuenow={held(stat.value)}
                        aria-orientation="vertical"
                        tabIndex={stat.id === stop ? 0 : -1}
                        disabled={disabled}
                        className="ui-radar-pad-handle"
                        data-stat={stat.id}
                        data-order={lit || undefined}
                        style={{ left: point.x, top: point.y }}
                        onFocus={() => setActive(stat.id)}
                        {...grab(stat.id, false)}
                    >
                        <span
                            className="ui-radar-pad-lamp"
                            aria-hidden="true"
                        />
                    </button>
                );
            })}
        </div>
    );
}
