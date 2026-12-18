const SPAN = /(^|[^*])\*(?!\*)([^*\n]+)\*(?!\*)/g;
const THIRD_PERSON = /^(?:she|he|they|her|his|their)\s/i;
const FIRST_PERSON =
    /^(?:I|I'[a-z]+|I’[a-z]+|my|we|you|your|no|not|never|so|very|really)\s/i;
const LOWERCASE_START = /^\p{Ll}/u;

export function isGesture(inner: string): boolean {
    const text = inner.trim();
    const words = text.split(' ').filter(Boolean);
    if (words.length < 2) return false;
    if (THIRD_PERSON.test(text)) return true;
    const lower = LOWERCASE_START.test(text);
    if (lower && words.length >= 4) return true;
    return (lower || words.length >= 3) && !FIRST_PERSON.test(text);
}

export function spoken(text: string | null | undefined): string {
    return (text ?? '')
        .replace(SPAN, (span, before: string, inner: string) =>
            isGesture(inner) ? `${before} ` : span,
        )
        .replace(/\s{2,}/g, ' ')
        .trim();
}

export type LinePart = { kind: 'gesture' | 'said'; text: string };

export function lineParts(text: string | null | undefined): LinePart[] {
    const line = text ?? '';
    const parts: LinePart[] = [];
    let from = 0;
    for (const span of line.matchAll(SPAN)) {
        if (!isGesture(span[2])) continue;
        const start = span.index + span[1].length;
        if (start > from)
            parts.push({ kind: 'said', text: line.slice(from, start) });
        parts.push({ kind: 'gesture', text: span[2].trim() });
        from = span.index + span[0].length;
    }
    if (from < line.length)
        parts.push({ kind: 'said', text: line.slice(from) });
    return parts;
}
