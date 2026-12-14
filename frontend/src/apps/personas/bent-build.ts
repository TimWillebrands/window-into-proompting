import type { Bent, BentBuild, BentCatalogue } from '../../api/model';

export type Build = { bent: Bent; tack: Bent };

export const BENT_NAMES: Record<Bent, string> = {
    Unset: 'None',
    Normie: 'Normie',
    Empath: 'Empath',
    Psycho: 'Psycho',
    Schizo: 'Schizo',
    Narcissist: 'Narcissist',
    Autist: 'Autist',
};

export const settle = (build: Build): Build =>
    build.bent === 'Unset'
        ? { bent: 'Unset', tack: 'Unset' }
        : build.tack === build.bent
          ? { bent: build.bent, tack: 'Unset' }
          : build;

export const pick = (now: Build, id: Bent): Build => {
    const held = settle(now);
    if (id === 'Unset') return held;
    if (held.bent === 'Unset') return { bent: id, tack: 'Unset' };
    if (id === held.tack) return { bent: held.bent, tack: 'Unset' };
    if (id === held.bent) return { bent: held.tack, tack: 'Unset' };
    return { bent: held.bent, tack: id };
};

export const flip = (now: Build): Build => {
    const held = settle(now);
    return held.tack === 'Unset' ? held : { bent: held.tack, tack: held.bent };
};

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

export const roll = (
    catalogue: BentCatalogue,
    takenBents: readonly Bent[],
    random: () => number = Math.random,
): Build => {
    const counts = new Map<Bent, number>();
    for (const id of takenBents) counts.set(id, (counts.get(id) ?? 0) + 1);
    const bent = weighted(
        catalogue.bents.map(({ bent, often }) => [
            bent,
            Number(often) / (1 + (counts.get(bent) ?? 0)),
        ]),
        random(),
    );
    if (!bent) return { bent: 'Unset', tack: 'Unset' };
    if (random() < Number(catalogue.noTack)) return { bent, tack: 'Unset' };
    const tack = weighted(
        catalogue.builds
            .filter((b) => b.bent === bent && b.tack !== 'Unset')
            .map((b) => [b.tack, Number(b.workable)] as const),
        random(),
    );
    return { bent, tack: tack ?? 'Unset' };
};

export const buildName = (build: Build): string => {
    const held = settle(build);
    if (held.bent === 'Unset') return 'Not set';
    return held.tack === 'Unset'
        ? BENT_NAMES[held.bent]
        : `${BENT_NAMES[held.bent]} → ${BENT_NAMES[held.tack]}`;
};
