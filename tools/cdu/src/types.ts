export type Kind = 'build' | 'review' | 'sort' | 'look';
export type Outcome = 'handed-in' | 'reviewed' | 'sorted' | 'told' | 'put-down' | 'left' | 'out-of-time' | 'out-of-money' | 'stopped' | 'restarted' | 'failed';
export type Checks = 'none' | 'pending' | 'passing' | 'failing';
export type Verdict = 'approve' | 'changes';

export interface Engineer {
    id: string;
    name: string;
}

export interface TicketInHand {
    number: number;
    title: string;
    issue: number | null;
    branch: string | null;
    pr: number | null;
}

interface OrderBase {
    id: string;
    world: string;
    engineer: Engineer;
    identity: string;
    brief: string;
    colleagues: string[];
    minutes: number;
    usd: number;
}

export type StintOrder = OrderBase & ({ kind: 'build' | 'review'; ticket: TicketInHand } | { kind: 'sort' | 'look'; ticket: null });

export interface Commit {
    sha: string;
    subject: string;
}

export interface Stat {
    files: number;
    insertions: number;
    deletions: number;
}

export interface Stint {
    id: string;
    world: string;
    kind: Kind;
    engineer: Engineer;
    ticket: number | null;
    branch: string | null;
    pr: number | null;
    startedAt: number;
    endedAt: number | null;
    outcome: Outcome | null;
    usd: number;
    commits: Commit[];
    stat: Stat | null;
    said: string | null;
    error: string | null;
}

export interface Pr {
    number: number;
    url: string;
    title: string;
    state: 'OPEN' | 'MERGED' | 'CLOSED';
    draft: boolean;
    checks: Checks;
    conflicts: boolean;
}

export interface Trouble {
    status: number | null;
    text: string;
    since: number;
}

export interface Allowance {
    usd: number;
    capUsd: number;
}
