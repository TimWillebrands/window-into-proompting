import {
    ChatGap,
    Expander,
    HudPanel,
    Icon,
    Text,
    Toolbar,
    ToolbarButton,
} from '@partytown/ui';
import { Fragment, type ReactNode, useEffect, useState } from 'react';
import { create } from 'zustand';

export const GAP_VARIANTS = [
    ['off', 'Today: no time'],
    ['dividers', 'A: Story dividers'],
    ['breathing', 'B: Breathing room'],
    ['since', 'C: Since you were here'],
    ['episodes', 'D: Folded episodes'],
] as const;

export type GapVariant = (typeof GAP_VARIANTS)[number][0];

const PARAM = 'gaps';
const fromUrl = (): GapVariant => {
    if (typeof window === 'undefined') return 'dividers';
    const v = new URLSearchParams(window.location.search).get(PARAM);
    return GAP_VARIANTS.some(([k]) => k === v) ? (v as GapVariant) : 'dividers';
};

export const useGapVariant = create<{
    variant: GapVariant;
    set: (v: GapVariant) => void;
}>((set) => ({
    variant: fromUrl(),
    set: (variant) => {
        const url = new URL(window.location.href);
        url.searchParams.set(PARAM, variant);
        window.history.replaceState(window.history.state, '', url);
        set({ variant });
    },
}));

export function GapSwitcher() {
    const { variant, set } = useGapVariant();
    const i = GAP_VARIANTS.findIndex(([k]) => k === variant);
    const step = (d: number) =>
        set(
            GAP_VARIANTS[
                (i + d + GAP_VARIANTS.length) % GAP_VARIANTS.length
            ][0],
        );
    // biome-ignore lint/correctness/useExhaustiveDependencies: step closes over the current index
    useEffect(() => {
        const onKey = (e: KeyboardEvent) => {
            const t = e.target as HTMLElement | null;
            if (
                t?.closest('input, textarea, select, [contenteditable]') ||
                e.ctrlKey ||
                e.metaKey ||
                e.altKey
            )
                return;
            if (e.key === '[') step(-1);
            if (e.key === ']') step(1);
        };
        window.addEventListener('keydown', onKey);
        return () => window.removeEventListener('keydown', onKey);
    }, [i]);
    if (!import.meta.env.DEV) return null;
    return (
        <HudPanel
            anchor="bottom"
            className="fixed bottom-12 left-1/2 z-[9999] -translate-x-1/2"
        >
            <Toolbar variant="bare" labels="right" aria-label="Time gaps">
                <ToolbarButton
                    icon={<Icon name="back" />}
                    title="Previous variant ( [ )"
                    onClick={() => step(-1)}
                />
                <Text strong>
                    Time gaps · {GAP_VARIANTS[i]?.[1] ?? variant}
                </Text>
                <ToolbarButton
                    icon={<Icon name="forward" />}
                    title="Next variant ( ] )"
                    onClick={() => step(1)}
                />
            </Toolbar>
        </HudPanel>
    );
}

const MIN = 60_000;
const HOUR = 60 * MIN;
export const BURST = 5 * MIN;
const LATER = 30 * MIN;
const EPISODE = 45 * MIN;

const partOf = (d: Date) => {
    const h = d.getHours();
    return h < 5
        ? 'night'
        : h < 12
          ? 'morning'
          : h < 17
            ? 'afternoon'
            : h < 22
              ? 'evening'
              : 'night';
};

const dayStart = (ms: number) => {
    const d = new Date(ms);
    d.setHours(0, 0, 0, 0);
    return d.getTime();
};

const daysBetween = (a: number, b: number) =>
    Math.round((dayStart(b) - dayStart(a)) / (24 * HOUR));

export function dayPhrase(ms: number, now = Date.now()): string {
    const d = new Date(ms);
    const part = partOf(d);
    const days = daysBetween(ms, now);
    if (days <= 0) return part === 'night' ? 'Tonight' : `This ${part}`;
    if (days === 1)
        return part === 'night' ? 'Last night' : `Yesterday ${part}`;
    const weekday = d.toLocaleDateString('en-GB', { weekday: 'long' });
    if (days < 7) return `${weekday} ${part}`;
    return `${d.toLocaleDateString('en-GB', { weekday: 'short', day: 'numeric', month: 'short' })}, ${part}`;
}

export function laterPhrase(from: number, to: number): string {
    const gap = to - from;
    if (gap < 55 * MIN)
        return `${Math.round(gap / (5 * MIN)) * 5} minutes later`;
    if (gap < 90 * MIN) return 'An hour later';
    const a = partOf(new Date(from));
    const b = partOf(new Date(to));
    if (gap >= 3 * HOUR && a !== b)
        return b === 'night' ? 'That night' : `That ${b}`;
    return `${Math.round(gap / HOUR)} hours later`;
}

export function ago(ms: number, now = Date.now()): string {
    const gap = now - ms;
    if (gap < MIN) return 'just now';
    if (gap < HOUR) return `${Math.round(gap / MIN)} min ago`;
    if (daysBetween(ms, now) === 0) return `${Math.round(gap / HOUR)} h ago`;
    if (daysBetween(ms, now) === 1) return 'yesterday';
    return `${daysBetween(ms, now)} days ago`;
}

export const clock = (ms: number) =>
    new Date(ms).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });

export const fullTime = (ms: number) =>
    new Date(ms).toLocaleString('en-GB', {
        weekday: 'long',
        day: 'numeric',
        month: 'long',
        hour: '2-digit',
        minute: '2-digit',
    });

const breath = (gap: number) =>
    gap < 2 * MIN
        ? 0
        : Math.min(56, Math.round(7.5 * Math.log2(1 + gap / (2 * MIN))));

const PLACES_SEEN = 'places-seen.prototype';

export function usePlaceSeenAt(
    roomId: string,
    shown: boolean,
): number | undefined {
    const [seenAt] = useState<number | undefined>(() => {
        try {
            return JSON.parse(localStorage.getItem(PLACES_SEEN) ?? '{}')[
                roomId
            ];
        } catch {
            return undefined;
        }
    });
    useEffect(() => {
        if (!shown) return;
        const mark = () => {
            try {
                const all = JSON.parse(
                    localStorage.getItem(PLACES_SEEN) ?? '{}',
                );
                all[roomId] = Date.now();
                localStorage.setItem(PLACES_SEEN, JSON.stringify(all));
            } catch {}
        };
        const timer = window.setInterval(mark, 30_000);
        window.addEventListener('beforeunload', mark);
        return () => {
            mark();
            window.clearInterval(timer);
            window.removeEventListener('beforeunload', mark);
        };
    }, [roomId, shown]);
    return seenAt;
}

export interface Beat {
    at: number;
    broke: boolean;
    time?: string;
    title?: string;
}

export interface TimelineProps<T> {
    items: T[];
    at: (item: T) => number | null | undefined;
    keyOf: (item: T) => string | number;
    render: (item: T, beat: Beat, index: number) => ReactNode;
    who?: (item: T) => string;
    gist?: (item: T) => string;
    seenAt?: number;
}

export function Timeline<T>({
    items,
    at,
    keyOf,
    render,
    who,
    gist,
    seenAt,
}: TimelineProps<T>) {
    const variant = useGapVariant((s) => s.variant);
    const now = Date.now();

    let last = 0;
    const times = items.map((item) => {
        const t = Number(at(item) ?? 0);
        if (t > 0) last = t;
        return last;
    });
    const gapAt = (i: number) =>
        i === 0 || !times[i] || !times[i - 1] ? 0 : times[i] - times[i - 1];
    const beat = (i: number): Beat => ({
        at: times[i],
        broke: variant !== 'off' && gapAt(i) >= BURST,
        title: variant !== 'off' && times[i] ? fullTime(times[i]) : undefined,
        time:
            variant === 'breathing' &&
            times[i] &&
            (i === 0 || gapAt(i) >= 15 * MIN)
                ? i === 0 || daysBetween(times[i - 1], times[i]) > 0
                    ? `${daysBetween(times[i], now) === 0 ? 'Today' : new Date(times[i]).toLocaleDateString('en-GB', { weekday: 'short' })} ${clock(times[i])}`
                    : clock(times[i])
                : variant === 'since' &&
                    times[i] &&
                    (i === 0 || gapAt(i) >= BURST)
                  ? ago(times[i], now)
                  : undefined,
    });
    const line = (i: number) => (
        <Fragment key={keyOf(items[i])}>
            {render(items[i], beat(i), i)}
        </Fragment>
    );

    const divider = (i: number, first: boolean) => {
        const t = times[i];
        if (!t) return null;
        if (first || daysBetween(times[i - 1], t) > 0)
            return (
                <ChatGap
                    key={`gap-${keyOf(items[i])}`}
                    kind="day"
                    label={dayPhrase(t, now)}
                    title={fullTime(t)}
                />
            );
        if (gapAt(i) >= LATER)
            return (
                <ChatGap
                    key={`gap-${keyOf(items[i])}`}
                    kind="later"
                    label={laterPhrase(times[i - 1], t)}
                    title={fullTime(t)}
                />
            );
        return null;
    };

    if (variant === 'off') return <>{items.map((_, i) => line(i))}</>;

    if (variant === 'dividers')
        return <>{items.flatMap((_, i) => [divider(i, i === 0), line(i)])}</>;

    if (variant === 'breathing')
        return (
            <>
                {items.flatMap((_, i) => [
                    i > 0 && breath(gapAt(i)) > 0 ? (
                        <ChatGap
                            key={`gap-${keyOf(items[i])}`}
                            kind="space"
                            space={breath(gapAt(i))}
                        />
                    ) : null,
                    line(i),
                ])}
            </>
        );

    if (variant === 'since') {
        const firstNew = seenAt ? times.findIndex((t) => t > seenAt) : -1;
        return (
            <>
                {items.flatMap((_, i) => [
                    i === firstNew && seenAt ? (
                        <ChatGap
                            key="since"
                            kind="new"
                            label={`New since you were here · you left ${ago(seenAt, now)}`}
                            title={`You last read this ${fullTime(seenAt)}`}
                        />
                    ) : null,
                    line(i),
                ])}
                {seenAt && firstNew === -1 && items.length > 0 ? (
                    <ChatGap
                        kind="later"
                        label={`Nothing new since you were here (${ago(seenAt, now)})`}
                    />
                ) : null}
                {!seenAt ? (
                    <ChatGap
                        kind="later"
                        label="First time reading this here"
                    />
                ) : null}
            </>
        );
    }

    const episodes: number[][] = [];
    items.forEach((_, i) => {
        if (i === 0 || gapAt(i) >= EPISODE) episodes.push([i]);
        else episodes[episodes.length - 1].push(i);
    });
    return (
        <>
            {episodes.map((ep, n) => {
                const head = ep[0];
                if (n === episodes.length - 1)
                    return (
                        <Fragment key={`ep-${keyOf(items[head])}`}>
                            {divider(head, n === 0)}
                            {ep.map(line)}
                        </Fragment>
                    );
                const people = who
                    ? [...new Set(ep.map((i) => who(items[i])))]
                    : [];
                const said = gist ? gist(items[head]) : '';
                const span =
                    times[ep[ep.length - 1]] - times[head] >= 2 * MIN
                        ? ` (${clock(times[head])}–${clock(times[ep[ep.length - 1]])})`
                        : ` (${clock(times[head])})`;
                return (
                    <Episode
                        key={`ep-${keyOf(items[head])}`}
                        count={ep.length}
                        title={`${times[head] ? `${dayPhrase(times[head], now)}${span}` : 'Earlier'}${people.length ? ` · ${people.join(', ')}` : ''}`}
                        gist={said}
                    >
                        {ep.map(line)}
                    </Episode>
                );
            })}
        </>
    );
}

function Episode({
    title,
    count,
    gist,
    children,
}: {
    title: string;
    count: number;
    gist: string;
    children: ReactNode;
}) {
    const [open, setOpen] = useState(false);
    return (
        <>
            <Expander
                open={open}
                onOpenChange={setOpen}
                count={count}
                title={title}
            >
                {children}
            </Expander>
            {!open && gist ? (
                <Text as="p" tone="muted" italic className="mb-1.5 pl-5">
                    “{gist.length > 90 ? `${gist.slice(0, 90)}…` : gist}”
                </Text>
            ) : null}
        </>
    );
}
