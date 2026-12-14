import {
    type ComponentPropsWithRef,
    type CSSProperties,
    type KeyboardEvent,
    useRef,
} from 'react';

export type AxisPadAxis = { low: string; high: string };

export type AxisPadPoint = { id: string; label: string } & (
    | { x: number; y: number; z?: undefined }
    | { z: number; x?: undefined; y?: undefined }
);

export type AxisPadMarker = { x: number; y: number; z?: number };

type Peer = AxisPadMarker & { id: string; label: string };

export type AxisPadProps = Omit<
    ComponentPropsWithRef<'div'>,
    'children' | 'onChange'
> & {
    label: string;
    xAxis: AxisPadAxis;
    yAxis: AxisPadAxis;
    zAxis?: AxisPadAxis;
    points: ReadonlyArray<AxisPadPoint>;
    first?: string | null;
    second?: string | null;
    firstLabel?: string;
    secondLabel?: string;
    marker?: AxisPadMarker | null;
    peers?: ReadonlyArray<Peer>;
    onPick?: (id: string) => void;
    disabled?: boolean;
};

const FIELD = 208;
const GAP = 6;
const RAIL = 56;
const REACH = 0.36;
const LAMP = 9;
const CLEAR = 13;
const HEAD = 7;

const unit = (n: number) =>
    Math.min(1, Math.max(-1, Number.isFinite(n) ? n : 0));

const across = (x: number) => FIELD / 2 + unit(x) * REACH * FIELD;
const down = (y: number) => FIELD / 2 - unit(y) * REACH * FIELD;
const railX = FIELD + GAP + RAIL / 2;

const place = (point: AxisPadPoint) =>
    point.z === undefined
        ? { x: across(point.x), y: down(point.y) }
        : { x: railX, y: down(point.z) };

const steps: Record<string, 1 | -1> = {
    ArrowRight: 1,
    ArrowDown: 1,
    ArrowLeft: -1,
    ArrowUp: -1,
};

function link(from: { x: number; y: number }, to: { x: number; y: number }) {
    const dx = to.x - from.x;
    const dy = to.y - from.y;
    const length = Math.hypot(dx, dy);
    if (length < CLEAR * 2 + HEAD) return null;
    const ux = dx / length;
    const uy = dy / length;
    const tip = { x: to.x - ux * CLEAR, y: to.y - uy * CLEAR };
    const base = { x: tip.x - ux * HEAD, y: tip.y - uy * HEAD };
    return {
        line: {
            x1: from.x + ux * CLEAR,
            y1: from.y + uy * CLEAR,
            x2: base.x,
            y2: base.y,
        },
        head: [
            `${tip.x},${tip.y}`,
            `${base.x - uy * (HEAD / 2)},${base.y + ux * (HEAD / 2)}`,
            `${base.x + uy * (HEAD / 2)},${base.y - ux * (HEAD / 2)}`,
        ].join(' '),
    };
}

function peerMarks(
    peers: ReadonlyArray<Peer>,
    points: ReadonlyArray<AxisPadPoint>,
    rail = false,
) {
    const groups = new Map<string, Peer[]>();
    for (const peer of peers) {
        if (rail && peer.z === undefined) continue;
        const key = rail ? `${peer.z}` : `${peer.x},${peer.y}`;
        const group = groups.get(key);
        if (group) group.push(peer);
        else groups.set(key, [peer]);
    }

    return Array.from(groups.values(), (group) => {
        const peer = group[0];
        const label = group.map((item) => item.label).join(', ');
        const left = rail ? railX + 18 : across(peer.x);
        const onButton =
            !rail &&
            points.some((point) => point.x === peer.x && point.y === peer.y);
        const top = rail
            ? down(peer.z ?? 0)
            : down(peer.y) - (onButton ? 21 : 0);
        return (
            <span
                key={peer.id}
                className="ui-axis-pad-peer"
                role="img"
                aria-label={label}
                title={label}
                style={{ left, top }}
            >
                {group.length > 1 ? group.length : null}
            </span>
        );
    });
}

export function AxisPad({
    label,
    xAxis,
    yAxis,
    zAxis,
    points,
    first = null,
    second = null,
    firstLabel = 'first',
    secondLabel = 'second',
    marker,
    peers,
    onPick,
    disabled = false,
    className,
    style,
    onKeyDown,
    ...rest
}: AxisPadProps) {
    const root = useRef<HTMLDivElement>(null);
    const shown = points.filter((point) => zAxis || point.z === undefined);
    const ids = shown.map((point) => point.id);
    const stop = first !== null && ids.includes(first) ? first : ids[0];
    const width = zAxis ? FIELD + GAP + RAIL : FIELD;

    const focus = (to: string | undefined) => {
        if (to === undefined) return;
        const all = Array.from(
            root.current?.querySelectorAll<HTMLElement>('[data-point]') ?? [],
        );
        for (const item of all)
            item.tabIndex = item.dataset.point === to ? 0 : -1;
        all.find((item) => item.dataset.point === to)?.focus();
    };

    const handleKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
        onKeyDown?.(event);
        if (event.defaultPrevented || disabled) return;
        const from = (event.target as HTMLElement).dataset.point;
        if (from === undefined) return;
        const step = steps[event.key];
        if (step) {
            event.preventDefault();
            const index = ids.indexOf(from);
            focus(ids[(index + step + ids.length) % ids.length]);
            return;
        }
        if (event.key === 'Home' || event.key === 'End') {
            event.preventDefault();
            focus(event.key === 'Home' ? ids[0] : ids.at(-1));
        }
    };

    const start = shown.find((point) => point.id === first);
    const end = shown.find((point) => point.id === second);
    const arrow = start && end ? link(place(start), place(end)) : null;

    return (
        // biome-ignore lint/a11y/useSemanticElements: a pad is a set of toggle buttons, not a form fieldset
        <div
            ref={root}
            role="group"
            aria-label={label}
            className={className ? `ui-axis-pad ${className}` : 'ui-axis-pad'}
            data-disabled={disabled ? '' : undefined}
            style={
                {
                    ...style,
                    '--ui-axis-pad-width': `${width}px`,
                    '--ui-axis-pad-field': `${FIELD}px`,
                    '--ui-axis-pad-rail-x': `${railX}px`,
                    '--ui-axis-pad-strip-x': `${FIELD + GAP}px`,
                    '--ui-axis-pad-rail': `${RAIL}px`,
                } as CSSProperties
            }
            onKeyDown={handleKeyDown}
            {...rest}
        >
            <span className="ui-axis-pad-field" aria-hidden="true" />
            {zAxis && (
                <>
                    <span className="ui-axis-pad-strip" aria-hidden="true" />
                    {marker?.z !== undefined && (
                        <span
                            className="ui-axis-pad-level"
                            aria-hidden="true"
                            style={{
                                top: Math.min(FIELD / 2, down(marker.z)),
                                height: Math.abs(down(marker.z) - FIELD / 2),
                            }}
                        />
                    )}
                </>
            )}
            {arrow && (
                <svg
                    className="ui-axis-pad-link"
                    viewBox={`0 0 ${width} ${FIELD}`}
                    width={width}
                    height={FIELD}
                    aria-hidden="true"
                >
                    <line {...arrow.line} />
                    <polygon points={arrow.head} />
                </svg>
            )}
            {peers?.length ? peerMarks(peers, shown) : null}
            {zAxis && peers?.length ? peerMarks(peers, shown, true) : null}
            <span className="ui-axis-pad-cap" data-edge="top">
                {yAxis.high}
            </span>
            <span className="ui-axis-pad-cap" data-edge="bottom">
                {yAxis.low}
            </span>
            <span className="ui-axis-pad-cap" data-edge="left">
                {xAxis.low}
            </span>
            <span className="ui-axis-pad-cap" data-edge="right">
                {xAxis.high}
            </span>
            {zAxis && (
                <>
                    <span className="ui-axis-pad-cap" data-edge="rail-top">
                        {zAxis.high}
                    </span>
                    <span className="ui-axis-pad-cap" data-edge="rail-bottom">
                        {zAxis.low}
                    </span>
                </>
            )}
            {marker && (
                <span
                    className="ui-axis-pad-mark"
                    aria-hidden="true"
                    style={{ left: across(marker.x), top: down(marker.y) }}
                />
            )}
            {marker && zAxis && marker.z !== undefined && (
                <span
                    className="ui-axis-pad-mark"
                    data-on="rail"
                    aria-hidden="true"
                    style={{ left: railX, top: down(marker.z) }}
                />
            )}
            {shown.map((point) => {
                const at = place(point);
                const order =
                    point.id === first ? 1 : point.id === second ? 2 : 0;
                const said =
                    order === 1 ? firstLabel : order === 2 ? secondLabel : null;
                return (
                    <button
                        key={point.id}
                        type="button"
                        aria-pressed={order > 0}
                        tabIndex={point.id === stop ? 0 : -1}
                        disabled={disabled}
                        className="ui-axis-pad-point"
                        data-point={point.id}
                        data-order={order || undefined}
                        style={{ left: at.x, top: at.y - LAMP }}
                        onClick={() => onPick?.(point.id)}
                    >
                        <span className="ui-axis-pad-lamp" aria-hidden="true" />
                        <span className="ui-axis-pad-name">
                            {point.label}
                            {said && (
                                <span className="ui-axis-pad-said">
                                    ({said})
                                </span>
                            )}
                        </span>
                    </button>
                );
            })}
        </div>
    );
}
