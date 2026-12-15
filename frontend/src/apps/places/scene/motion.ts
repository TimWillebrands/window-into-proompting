import type { Body } from '../../../api/model/body';
import { PAIRED } from '../figure/moves';
import type { Pt } from '../iso/iso';
import { toMs } from '../places-lib';
import {
    entrance,
    groundAt,
    pathIn,
    type Scene,
    type Slot,
    standHeight,
} from './scene';

export const STEP_MS = 280;
export const DOOR_PAUSE_MS = 700;

export interface Walk {
    path: Pt[];
    startedAt: number;
    out?: boolean;
}

const doorWalkMs = (path: Pt[], trip: number) =>
    Math.max(1, Math.min(Math.max(1, path.length - 1) * STEP_MS, trip / 2));

export interface Pose {
    tile: Pt;
    moving: boolean;
    slot?: Slot;
    toward?: Pt;
}

const sitsDown = (b: Body) =>
    b.posture === 'Sitting' || b.posture === 'Lying' || b.posture === 'Walking';

export function targets(
    scene: Scene,
    placeId: string | undefined,
    bodies: Body[],
): Map<string, Slot> {
    const bySpot = new Map<string, Body[]>();
    for (const b of bodies) {
        const spot =
            (b.destPlaceId ?? b.placeId) === placeId
                ? (b.destSpotId ?? b.spotId)
                : undefined;
        if (!spot) continue;
        bySpot.set(spot, [...(bySpot.get(spot) ?? []), b]);
    }
    const out = new Map<string, Slot>();
    for (const [spotId, here] of bySpot) {
        const spot = scene.spots[spotId];
        const ordered = [...here].sort((a, b) =>
            (a.participantId ?? '').localeCompare(b.participantId ?? ''),
        );
        if (!spot) {
            for (const b of ordered)
                out.set(b.participantId ?? '', { tile: entrance(scene) });
            continue;
        }
        const seats = [...spot.seats];
        const stands = [...spot.stands];
        if (groundAt(scene, spot.at) === 'stage') {
            const lead = ordered.find(
                (b) => b.pose === 'strike' || b.pose === 'bow',
            );
            if (lead?.participantId) {
                const centre = stands.shift();
                if (centre) out.set(lead.participantId, centre);
            }
            for (const b of ordered) {
                if (!b.participantId || b.pose !== 'cheer') continue;
                const spectator = stands.findIndex(
                    ({ tile }) =>
                        tile.y > spot.at.y && groundAt(scene, tile) !== 'stage',
                );
                if (spectator >= 0)
                    out.set(b.participantId, stands.splice(spectator, 1)[0]);
            }
        }
        for (const b of ordered) {
            const id = b.participantId;
            if (
                !id ||
                out.has(id) ||
                !b.poseWith ||
                !b.pose ||
                !PAIRED.has(b.pose)
            )
                continue;
            const partner = ordered.find(
                (other) =>
                    other.participantId === b.poseWith &&
                    other.poseWith === id &&
                    other.pose === b.pose,
            );
            if (!partner) continue;
            for (const first of stands) {
                const second = stands.find(
                    ({ tile }) =>
                        Math.abs(tile.x - first.tile.x) +
                            Math.abs(tile.y - first.tile.y) ===
                            1 &&
                        standHeight(scene, tile) ===
                            standHeight(scene, first.tile),
                );
                if (!second) continue;
                out.set(id, first);
                out.set(b.poseWith, second);
                stands.splice(stands.indexOf(second), 1);
                stands.splice(stands.indexOf(first), 1);
                break;
            }
        }
        for (const b of ordered) {
            if (out.has(b.participantId ?? '')) continue;
            const slot = (sitsDown(b) && seats.shift()) ||
                stands.shift() ||
                seats.shift() || { tile: spot.at };
            out.set(b.participantId ?? '', slot);
        }
    }
    return out;
}

export function poseOf(
    b: Body,
    scene: Scene,
    placeId: string | undefined,
    sceneOf: (placeId: string | null | undefined) => string | undefined,
    walks: Map<string, Walk>,
    shown: Map<string, Pt>,
    slots: Map<string, Slot>,
    now: number,
): Pose | null {
    const id = b.participantId ?? '';
    const leaving =
        b.destPlaceId && b.placeId === placeId && b.destPlaceId !== placeId;
    const arriving =
        b.destPlaceId && b.destPlaceId === placeId && b.placeId !== placeId;
    if (leaving || arriving) {
        const start = toMs(b.departedAt);
        const end = toMs(b.arriveAt);
        if (leaving) {
            let walk = walks.get(id);
            if (!walk?.out || walk.startedAt !== start) {
                const from =
                    shown.get(id) ??
                    scene.spots[b.spotId ?? '']?.at ??
                    entrance(scene);
                const door = entrance(
                    scene,
                    sceneOf(b.destPlaceId),
                    b.destPlaceId,
                );
                walk = {
                    path: pathIn(scene, round(from), door),
                    startedAt: start,
                    out: true,
                };
                walks.set(id, walk);
            }
            const ms = doorWalkMs(walk.path, end - start);
            if (now - start < ms) return along(walk.path, (now - start) / ms);
            if (now - start < ms + DOOR_PAUSE_MS)
                return { tile: walk.path[walk.path.length - 1], moving: false };
            return null;
        }
        const door = entrance(scene, sceneOf(b.placeId), b.placeId);
        const slot = slots.get(id);
        const path = pathIn(scene, door, round(slot?.tile ?? door));
        const ms = doorWalkMs(path, end - start);
        if (end - now > ms + DOOR_PAUSE_MS) return null;
        if (end - now > ms) return { tile: door, moving: false };
        return { ...along(path, 1 - (end - now) / ms), slot };
    }
    if ((b.destPlaceId ?? b.placeId) !== placeId) return null;
    const slot = slots.get(id);
    const walk = walks.get(id);
    if (walk && !walk.out) {
        const total = Math.max(1, walk.path.length - 1) * STEP_MS;
        const t = (now - walk.startedAt) / total;
        if (t < 1) return { ...along(walk.path, t), slot };
    }
    return {
        tile: slot?.tile ?? shown.get(id) ?? entrance(scene),
        moving: false,
        slot,
    };
}

export const round = (p: Pt): Pt => ({
    x: Math.round(p.x),
    y: Math.round(p.y),
});

export function along(path: Pt[], t: number): Pose {
    if (path.length === 0) return { tile: { x: 0, y: 0 }, moving: false };
    if (path.length === 1 || t >= 1)
        return { tile: path[path.length - 1], moving: t < 1 };
    const f = Math.max(0, t) * (path.length - 1);
    const i = Math.floor(f);
    const a = path[i];
    const b = path[i + 1];
    return {
        tile: {
            x: a.x + (b.x - a.x) * (f - i),
            y: a.y + (b.y - a.y) * (f - i),
        },
        moving: true,
        toward: b,
    };
}
