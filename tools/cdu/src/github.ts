import { must } from './exec.ts';
import type { Checks, Pr, Verdict } from './types.ts';

export interface Word {
    id: string;
    author: string;
    verdict: Verdict | 'comment';
    body: string;
    at: string;
}

export interface Seen {
    pr: Pr;
    known: boolean;
    branch: string;
    tip: string;
    merge: string | null;
}

export interface Issue {
    number: number;
    title: string;
    body: string;
    url: string;
}

export const Mark = '<!-- the works -->';
const Trusted = new Set(['OWNER', 'MEMBER', 'COLLABORATOR']);
const Bad = new Set(['FAILURE', 'TIMED_OUT', 'CANCELLED', 'ACTION_REQUIRED', 'STARTUP_FAILURE', 'ERROR']);

export function checksOf(rollup: Record<string, unknown>[] | undefined): Checks {
    if (!rollup || rollup.length === 0) return 'none';
    if (rollup.some((c) => Bad.has(String(c.conclusion || c.state || '')))) return 'failing';
    if (rollup.some((c) => (c.status !== undefined ? c.status !== 'COMPLETED' : ['PENDING', 'EXPECTED'].includes(String(c.state))))) return 'pending';
    return 'passing';
}

export function quiet(text: string, issue: number | null): string {
    return text
        .replace(/(^|[^\w`/.])@(?=[A-Za-z0-9])/g, '$1@\u200b')
        .replace(/#(\d+)\b/g, (whole, n) => (Number(n) === issue ? whole : `#\u200b${n}`));
}

interface RawComment {
    id: string;
    author?: { login?: string };
    authorAssociation: string;
    body: string;
    createdAt: string;
}

interface RawReview extends Omit<RawComment, 'createdAt'> {
    state: string;
    submittedAt: string;
}

interface RawInline {
    id: number;
    user?: { login?: string };
    author_association: string;
    body: string;
    created_at: string;
    path: string;
    line: number | null;
}

interface RawIssue {
    number: number;
    title: string;
    body: string | null;
    html_url: string;
    author_association: string;
    pull_request?: unknown;
}

const Fields = 'number,url,title,state,isDraft,headRefName,headRefOid,statusCheckRollup,mergeable,mergeCommit';
const Verdicts: Record<string, Word['verdict']> = { APPROVED: 'approve', CHANGES_REQUESTED: 'changes', COMMENTED: 'comment' };

export class GitHub {
    private readonly repo: string;
    private readonly cwd: string;

    constructor(repo: string, cwd: string) {
        this.repo = repo;
        this.cwd = cwd;
    }

    private pr(...args: string[]) {
        return must('gh', ['pr', ...args, '--repo', this.repo], { cwd: this.cwd });
    }

    private async list<T>(path: string): Promise<T[]> {
        const pages = JSON.parse(await must('gh', ['api', '--paginate', '--slurp', `repos/${this.repo}/${path}`], { cwd: this.cwd })) as T[][];
        return pages.flat();
    }

    async view(number: number): Promise<Seen> {
        const raw = JSON.parse(await this.pr('view', String(number), '--json', Fields));
        return {
            pr: {
                number: raw.number, url: raw.url, title: raw.title, state: raw.state, draft: raw.isDraft,
                checks: checksOf(raw.statusCheckRollup), conflicts: raw.mergeable === 'CONFLICTING',
            },
            known: raw.mergeable !== 'UNKNOWN',
            branch: raw.headRefName,
            tip: raw.headRefOid,
            merge: raw.mergeCommit?.oid ?? null,
        };
    }

    async openFor(branch: string): Promise<number | null> {
        const open = JSON.parse(await this.pr('list', '--head', branch, '--state', 'open', '--json', 'number,isCrossRepository')) as { number: number; isCrossRepository: boolean }[];
        return open.find((p) => !p.isCrossRepository)?.number ?? null;
    }

    async create(branch: string, base: string, title: string, body: string, draft: boolean): Promise<number> {
        const url = await this.pr('create', '--head', branch, '--base', base, '--title', title, '--body', body, ...(draft ? ['--draft'] : []));
        return Number(url.split('/').pop());
    }

    async edit(number: number, title: string, body: string) {
        await this.pr('edit', String(number), '--title', title, '--body', body);
    }

    async ready(number: number, ready: boolean) {
        await this.pr('ready', String(number), ...(ready ? [] : ['--undo']));
    }

    async comment(number: number, body: string) {
        await this.pr('comment', String(number), '--body', `${body}\n\n${Mark}`);
    }

    async words(number: number): Promise<Word[]> {
        const { comments, reviews } = JSON.parse(await this.pr('view', String(number), '--json', 'comments,reviews')) as { comments: RawComment[]; reviews: RawReview[] };
        const inline = await this.list<RawInline>(`pulls/${number}/comments?per_page=100`);
        const words = [
            ...comments.map((c) => ({ id: c.id, author: c.author?.login, by: c.authorAssociation, verdict: 'comment' as const, body: c.body, at: c.createdAt })),
            ...reviews.filter((r) => Verdicts[r.state]).map((r) => ({ id: r.id, author: r.author?.login, by: r.authorAssociation, verdict: Verdicts[r.state], body: r.body, at: r.submittedAt })),
            ...inline.map((c) => ({
                id: `inline-${c.id}`, author: c.user?.login, by: c.author_association, verdict: 'comment' as const,
                body: `${c.path}${c.line ? `:${c.line}` : ''}: ${c.body}`, at: c.created_at,
            })),
        ];
        return words
            .filter((w) => Trusted.has(w.by) && !w.body.trimEnd().endsWith(Mark) && (w.verdict !== 'comment' || w.body.trim()))
            .sort((a, b) => a.at.localeCompare(b.at))
            .map(({ by: _, author, ...w }) => ({ ...w, author: author ?? 'ghost' }));
    }

    async issues(label: string): Promise<Issue[]> {
        const raw = await this.list<RawIssue>(`issues?labels=${label}&state=open&per_page=100`);
        return raw.filter((i) => !i.pull_request && Trusted.has(i.author_association)).map((i) => ({ number: i.number, title: i.title, body: i.body ?? '', url: i.html_url }));
    }
}
