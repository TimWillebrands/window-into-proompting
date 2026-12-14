import type {
    Bent,
    BentBuild,
    BentCatalogue,
    BentDegreeKind,
    Leanings,
    SecretBuild,
} from '../../api/model';

export type Build = { bent: Bent; tack: Bent };

export type Kind = Exclude<Bent, 'Unset'>;

export type Leans = Record<Kind, number>;

export type Shape = Build & {
    strength: number;
    degree: BentDegreeKind | null;
    secret: SecretBuild | null;
    build: BentBuild | null;
    name: string;
    stamina: number | null;
};

export const BENT_NAMES: Record<Bent, string> = {
    Unset: 'None',
    Normie: 'Normie',
    Empath: 'Empath',
    Psycho: 'Psycho',
    Schizo: 'Schizo',
    Narcissist: 'Narcissist',
    Autist: 'Autist',
};

export const SPOKES: readonly Kind[] = [
    'Normie',
    'Empath',
    'Narcissist',
    'Autist',
    'Psycho',
    'Schizo',
];

export const STEP = 5;

export const NO_LEANS: Leans = {
    Normie: 0,
    Empath: 0,
    Psycho: 0,
    Schizo: 0,
    Narcissist: 0,
    Autist: 0,
};

export const leansOf = (leanings?: Leanings | null): Leans | null => {
    if (!leanings) return null;
    const leans: Leans = {
        Normie: Number(leanings.normie ?? 0),
        Empath: Number(leanings.empath ?? 0),
        Psycho: Number(leanings.psycho ?? 0),
        Schizo: Number(leanings.schizo ?? 0),
        Narcissist: Number(leanings.narcissist ?? 0),
        Autist: Number(leanings.autist ?? 0),
    };
    return isUnset(leans) ? null : leans;
};

export const leaningsOf = (leans: Leans | null): Leanings | null =>
    leans && !isUnset(leans)
        ? {
              normie: leans.Normie,
              empath: leans.Empath,
              psycho: leans.Psycho,
              schizo: leans.Schizo,
              narcissist: leans.Narcissist,
              autist: leans.Autist,
          }
        : null;

export const isUnset = (leans: Leans): boolean =>
    SPOKES.every((kind) => leans[kind] <= 0);

export const sameLeans = (a: Leans | null, b: Leans | null): boolean =>
    a === b || (!!a && !!b && SPOKES.every((kind) => a[kind] === b[kind]));

export const settle = (build: Build): Build =>
    build.bent === 'Unset'
        ? { bent: 'Unset', tack: 'Unset' }
        : build.tack === build.bent
          ? { bent: build.bent, tack: 'Unset' }
          : build;

export const usualLeans = (catalogue: BentCatalogue, build: Build): Leans => {
    const held = settle(build);
    const leans = { ...NO_LEANS };
    if (held.bent === 'Unset') return leans;
    leans[held.bent] = Number(catalogue.usual);
    if (held.tack !== 'Unset') leans[held.tack] = Number(catalogue.usualTack);
    return leans;
};

const ranked = (catalogue: BentCatalogue, leans: Leans) =>
    catalogue.bents
        .map(({ bent }) => [bent as Kind, leans[bent as Kind] ?? 0] as const)
        .sort((a, b) => b[1] - a[1]);

export const buildOf = (
    catalogue: BentCatalogue | null | undefined,
    build: Build,
): BentBuild | null => {
    const held = settle(build);
    return (
        catalogue?.builds.find(
            (b) => b.bent === held.bent && b.tack === held.tack,
        ) ?? null
    );
};

export const buildName = (build: Build): string => {
    const held = settle(build);
    if (held.bent === 'Unset') return 'Not set';
    return held.tack === 'Unset'
        ? BENT_NAMES[held.bent]
        : `${BENT_NAMES[held.bent]} → ${BENT_NAMES[held.tack]}`;
};

const within = (leans: Leans, secret: SecretBuild): boolean => {
    const least = leansOf(secret.atLeast) ?? NO_LEANS;
    const most = leansOf(secret.atMost) ?? NO_LEANS;
    return SPOKES.every(
        (kind) => leans[kind] >= least[kind] && leans[kind] <= most[kind],
    );
};

export const shapeOf = (catalogue: BentCatalogue, leans: Leans): Shape => {
    const [first, second] = ranked(catalogue, leans);
    const strength = first?.[1] ?? 0;
    if (!first || strength <= 0)
        return {
            bent: 'Unset',
            tack: 'Unset',
            strength: 0,
            degree: null,
            secret: null,
            build: null,
            name: 'Not set',
            stamina: null,
        };
    const held: Build = {
        bent: first[0],
        tack:
            second && second[1] >= Number(catalogue.tackFloor)
                ? second[0]
                : 'Unset',
    };
    const degree =
        catalogue.degrees.filter((d) => Number(d.from) <= strength).at(-1) ??
        null;
    const secret = catalogue.secrets.find((s) => within(leans, s)) ?? null;
    const build = buildOf(catalogue, held);
    return {
        ...held,
        strength,
        degree,
        secret,
        build,
        name: secret?.name ?? `${degree?.prefix ?? ''}${buildName(held)}`,
        stamina: build
            ? Number(
                  degree?.degree === 'Kinda'
                      ? build.staminaKinda
                      : build.stamina,
              )
            : null,
    };
};

export const grow = (leans: Leans, kind: Kind, value: number): Leans => ({
    ...leans,
    [kind]: value,
});

export const flip = (catalogue: BentCatalogue, leans: Leans): Leans => {
    const { bent, tack } = shapeOf(catalogue, leans);
    if (bent === 'Unset' || tack === 'Unset') return leans;
    return { ...leans, [bent]: leans[tack], [tack]: leans[bent] };
};

export const teach = (
    catalogue: BentCatalogue,
    leans: Leans,
    kind: Kind,
): Leans => {
    const { bent, strength } = shapeOf(catalogue, leans);
    if (bent === 'Unset' || bent === kind) return leans;
    const floor = Number(catalogue.tackFloor);
    const others = Math.max(
        0,
        ...SPOKES.filter((k) => k !== bent && k !== kind).map((k) => leans[k]),
    );
    const taught = Math.max(
        floor,
        others + STEP,
        Math.min(Number(catalogue.usualTack), strength - STEP),
    );
    return {
        ...leans,
        [kind]: taught,
        [bent]: Math.max(strength, taught + STEP),
    };
};

const weighted = <T>(
    items: ReadonlyArray<readonly [T, number]>,
    roll: number,
): T | undefined => {
    let left = roll * items.reduce((sum, [, weight]) => sum + weight, 0);
    for (const [item, weight] of items) {
        left -= weight;
        if (left <= 0) return item;
    }
    return items.at(-1)?.[0];
};

const stepped = (from: number, to: number, roll: number): number =>
    from +
    Math.min(Math.floor(roll * ((to - from) / STEP + 1)), (to - from) / STEP) *
        STEP;

export const roll = (
    catalogue: BentCatalogue,
    takenBents: readonly Bent[],
    random: () => number = Math.random,
): Leans => {
    const counts = new Map<Bent, number>();
    for (const id of takenBents) counts.set(id, (counts.get(id) ?? 0) + 1);
    const bent = weighted(
        catalogue.bents.map(({ bent, often }) => [
            bent as Kind,
            Number(often) / (1 + (counts.get(bent) ?? 0)),
        ]),
        random(),
    );
    const leans = { ...NO_LEANS };
    if (!bent) return leans;
    const max = Number(catalogue.max);
    const floor = Number(catalogue.tackFloor);
    const tack =
        random() < Number(catalogue.noTack)
            ? undefined
            : weighted(
                  catalogue.builds
                      .filter((b) => b.bent === bent && b.tack !== 'Unset')
                      .map(
                          (b) => [b.tack as Kind, Number(b.workable)] as const,
                      ),
                  random(),
              );
    const faint = floor - 2 * STEP;
    const strength = stepped(tack ? floor + STEP : faint + STEP, max, random());
    for (const kind of SPOKES)
        if (kind !== bent && kind !== tack)
            leans[kind] = stepped(0, faint, random() * random());
    leans[bent] = strength;
    if (tack) leans[tack] = stepped(floor, strength - STEP, random());
    return leans;
};
