import * as THREE from 'three';
import { describe, expect, it } from 'vitest';
import { reachFor } from './contact';

function arm(side: 'l' | 'r') {
    const root = new THREE.Group();
    root.rotation.y = side === 'l' ? Math.PI / 3 : -Math.PI / 2;
    root.position.set(6, 1.05, 2);
    const upper = new THREE.Bone();
    const lower = new THREE.Bone();
    const hand = new THREE.Bone();
    root.add(upper);
    upper.add(lower);
    lower.add(hand);
    lower.position.y = -0.22;
    hand.position.y = -0.21;
    const bones = new Map([
        [`upperarm_${side}`, upper],
        [`lowerarm_${side}`, lower],
        [`hand_${side}`, hand],
    ]);
    return {
        reach: (v: THREE.Vector3, weight = 1) =>
            reachFor(bones, side, v.x, v.y, v.z, weight, root.quaternion),
        wrist: () => hand.getWorldPosition(new THREE.Vector3()),
        shoulder: root.position,
    };
}

describe('shared hand targets', () => {
    it.each(['l', 'r'] as const)(
        'meets a world-space target with the %s arm after turning',
        (side) => {
            const { reach, wrist } = arm(side);
            const goal = new THREE.Vector3(6.15, 1.1, 2.31);
            const start = wrist();
            reach(goal, 0);
            expect(wrist()).toEqual(start);
            reach(goal, 0.5);
            expect(wrist().distanceTo(start.lerp(goal, 0.5))).toBeLessThan(
                1e-6,
            );
            reach(goal);
            expect(wrist().distanceTo(goal)).toBeLessThan(1e-6);
        },
    );

    it('never stretches an arm to reach a distant partner', () => {
        const { reach, wrist, shoulder } = arm('r');
        reach(new THREE.Vector3(20, 1.05, 2));
        expect(shoulder.distanceTo(wrist())).toBeCloseTo(0.43, 3);
        expect(wrist().x).toBeCloseTo(6.43, 3);
    });
});
