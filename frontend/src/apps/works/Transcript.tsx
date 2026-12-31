import {
    Console,
    ConsoleLine,
    type ConsoleTone,
    Hyperlink,
} from '@partytown/ui';
import { useEffect, useRef, useState } from 'react';
import type { StintSummary } from '../../api/model/stintSummary';
import { fullDate } from '../board/board-lib';
import { useStintLines } from './works-api';
import { isRunning } from './works-lib';

const TONES: Record<string, ConsoleTone> = {
    heard: 'neutral',
    thought: 'muted',
    tool: 'go',
    failed: 'danger',
    status: 'muted',
};

const PROMPTS: Record<string, string> = {
    heard: '<',
    thought: '...',
    tool: '$',
    failed: '!!',
    status: '--',
};

const SHOWN = 400;

const unread = (status: unknown) =>
    Number(status) === 404
        ? 'The benches kept nothing of this sitting.'
        : Number(status) === 503
          ? "The benches don't answer, so what was said here before can't be read right now."
          : "What was said here before can't be read right now.";

export default function Transcript({
    stint,
    className,
}: {
    stint: StintSummary;
    className?: string;
}) {
    const { lines, error, loading, retry } = useStintLines(stint.id);
    const [all, setAll] = useState(false);
    const box = useRef<HTMLDivElement>(null);
    const atEnd = useRef(true);
    const count = lines.length;
    const gone = Number(error?.status) === 404;
    const shown = all ? lines : lines.slice(-SHOWN);
    const first = stint.name.split(' ')[0].toLowerCase();

    useEffect(() => {
        const el = box.current;
        if (el && atEnd.current && count > 0) el.scrollTop = el.scrollHeight;
    }, [count]);

    return (
        <Console
            ref={box}
            role="log"
            aria-label={`What ${stint.name} does at the bench`}
            tabIndex={0}
            className={className}
            onScroll={(e) => {
                const el = e.currentTarget;
                atEnd.current =
                    el.scrollHeight - el.scrollTop - el.clientHeight < 40;
            }}
        >
            {error && (
                <ConsoleLine tone={gone ? 'muted' : 'danger'}>
                    {unread(error.status)}{' '}
                    {!gone && <Hyperlink onClick={retry}>Try again</Hyperlink>}
                </ConsoleLine>
            )}
            {shown.length < count && (
                <Hyperlink onClick={() => setAll(true)}>
                    Show the {count - shown.length} lines before this
                </Hyperlink>
            )}
            {shown.map((l) => (
                <ConsoleLine
                    key={l.n}
                    prompt={PROMPTS[l.kind] ?? `${first}>`}
                    tone={TONES[l.kind] ?? 'default'}
                    title={fullDate(Number(l.at))}
                >
                    {l.text}
                </ConsoleLine>
            ))}
            {count === 0 && !error && (
                <ConsoleLine tone="muted">
                    {loading
                        ? 'Reading along…'
                        : isRunning(stint)
                          ? `${stint.name} just sat down. Nothing to see yet.`
                          : 'Nothing of this sitting was kept.'}
                </ConsoleLine>
            )}
        </Console>
    );
}
