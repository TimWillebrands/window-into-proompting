import type { Knot, Persona, PersonaCarries } from '../../api/model';

export const KNOT_LINE_MAX = 320;
export const LENS_MAX = 200;

export type Carried = {
    sore: string;
    cover: string;
    want: string;
    lens: string;
};

export type CarriedField = keyof Carried;

export const carriedOf = (
    persona: Pick<Persona, 'knot' | 'lens'>,
): Carried => ({
    sore: persona.knot?.sore ?? '',
    cover: persona.knot?.cover ?? '',
    want: persona.knot?.want ?? '',
    lens: persona.lens ?? '',
});

export const knotOf = (draft: Carried): Knot | null => {
    const sore = draft.sore.trim();
    return sore
        ? { sore, cover: draft.cover.trim(), want: draft.want.trim() }
        : null;
};

export const lensOf = (draft: Carried): string | null =>
    draft.lens.trim() || null;

export const coversNoSore = (draft: Carried): boolean =>
    !draft.sore.trim() && !!(draft.cover.trim() || draft.want.trim());

export const leavesSomeToTheWorld = (draft: Carried): boolean =>
    !draft.sore.trim() || !draft.lens.trim();

const readOff = (line: string | null | undefined) =>
    line?.trim() ? `Read off the sheet: ${line.trim()}` : undefined;

export function readBack(
    draft: Carried,
    carries: PersonaCarries | null | undefined,
): Partial<Record<CarriedField, string>> {
    if (!carries?.read) return {};
    const said: Partial<Record<CarriedField, string>> = {};
    if (!carries.knotAuthored && !draft.sore.trim()) {
        said.sore =
            readOff(carries.knot?.sore) ??
            'The World found nothing sore on the sheet.';
        if (!draft.cover.trim()) said.cover = readOff(carries.knot?.cover);
        if (!draft.want.trim()) said.want = readOff(carries.knot?.want);
    }
    if (!carries.lensAuthored && !draft.lens.trim())
        said.lens =
            readOff(carries.lens) ?? 'The World found no lens on the sheet.';
    return said;
}
