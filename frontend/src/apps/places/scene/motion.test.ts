import { describe, expect, it } from 'vitest';
import type { Body } from '../../../api/model/body';
import type { Place } from '../../../api/model/place';
import type { Pt } from '../iso/iso';
import { DOOR_PAUSE_MS, poseOf, STEP_MS, targets } from './motion';
import { entrance, groundAt, pathIn, standHeight } from './scene';
import { sceneFor } from './scenes';

const cafe: Place = {
    id: 'cafe',
    name: 'the Café',
    kind: 'public',
    scene: 'cafe',
    spots: [{ id: 'booth', name: 'booth' }],
};
const scene = sceneFor(cafe);
const sceneOf = () => undefined;
const TRIP = 60_000;

const pose = (b: Body, now: number) =>
    poseOf(
        b,
        scene,
        cafe.id,
        sceneOf,
        new Map(),
        new Map<string, Pt>(),
        targets(scene, cafe.id, [b]),
        now,
    );

describe('social spacing', () => {
    const guest = (
        participantId: string,
        pose?: string,
        poseWith?: string,
    ): Body => ({
        participantId,
        placeId: cafe.id,
        spotId: 'booth',
        pose,
        poseWith,
        posture: pose ? 'Standing' : 'Sitting',
    });

    it('reserves adjacent standing room for a pair in a busy booth, independent of join order', () => {
        const guests = [
            guest('a'),
            guest('b', 'high-five', 'd'),
            guest('c'),
            guest('d', 'high-five', 'b'),
        ];
        const slots = targets(scene, cafe.id, guests);
        expect(targets(scene, cafe.id, guests.reverse())).toEqual(slots);
        expect(slots.get('a')?.seat).toBeTruthy();
        expect(slots.get('c')?.seat).toBeTruthy();
        const tiles = ['b', 'd'].map((id) => {
            const slot = slots.get(id);
            if (!slot || slot.seat) throw new Error('Missing standing room');
            return slot.tile;
        });
        const [a, b] = tiles;
        expect(Math.abs(a.x - b.x) + Math.abs(a.y - b.y)).toBe(1);
        expect(standHeight(scene, a)).toBe(standHeight(scene, b));
    });

    it('lets a spectator cheer without displacing someone from their seat', () => {
        const slots = targets(scene, cafe.id, [
            guest('a', 'cheer', 'b'),
            guest('b'),
        ]);
        expect(slots.get('b')?.seat).toBeTruthy();
        expect(slots.get('a')?.seat).toBeFalsy();
    });

    it('puts a performer at centre stage and the cheering audience in front', () => {
        const slots = targets(scene, cafe.id, [
            { ...guest('a', 'cheer', 'b'), spotId: 'open-mic' },
            { ...guest('b', 'strike'), spotId: 'open-mic' },
        ]);
        const at = scene.spots['open-mic'].at;
        const audience = slots.get('a')?.tile ?? at;
        expect(slots.get('b')?.tile).toEqual(at);
        expect(audience.y).toBeGreaterThan(at.y);
        expect(groundAt(scene, audience)).not.toBe('stage');
    });
});

describe('walking between Places', () => {
    const arriving: Body = {
        participantId: 'a',
        placeId: 'lobby',
        destPlaceId: cafe.id,
        destSpotId: 'booth',
        departedAt: 0,
        arriveAt: TRIP,
    };
    const slot = targets(scene, cafe.id, [arriving]).get('a');
    const door = entrance(scene, undefined, 'lobby');
    const steps = pathIn(scene, door, slot?.tile ?? door).length - 1;

    it('shows up in the doorway, then walks in to reach the spot as the trip ends', () => {
        expect(steps).toBeGreaterThan(2);
        const walkIn = TRIP - steps * STEP_MS;
        expect(pose(arriving, walkIn - DOOR_PAUSE_MS - 50)).toBeNull();
        const inDoor = pose(arriving, walkIn - DOOR_PAUSE_MS / 2);
        expect(inDoor?.moving).toBe(false);
        expect(inDoor?.tile).toEqual(door);
        expect(inDoor?.slot).toBeUndefined();
        const mid = pose(arriving, TRIP - (steps * STEP_MS) / 2);
        expect(mid?.moving).toBe(true);
        const done = pose(arriving, TRIP + 10);
        expect(done?.moving).toBe(false);
        expect(done?.tile).toEqual(slot?.tile);
    });

    it('walks out at a walking pace, pauses in the doorway, then is gone', () => {
        const leaving: Body = {
            participantId: 'a',
            placeId: cafe.id,
            spotId: 'booth',
            destPlaceId: 'lobby',
            departedAt: 0,
            arriveAt: TRIP,
        };
        const out = pathIn(scene, scene.spots.booth.at, door).length - 1;
        expect(pose(leaving, STEP_MS)?.moving).toBe(true);
        expect(pose(leaving, out * STEP_MS - 50)?.moving).toBe(true);
        expect(pose(leaving, out * STEP_MS + 50)?.tile).toEqual(door);
        expect(pose(leaving, out * STEP_MS + DOOR_PAUSE_MS + 50)).toBeNull();
    });
});
