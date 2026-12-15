import * as THREE from 'three';

const shoulder = new THREE.Vector3();
const elbow = new THREE.Vector3();
const wrist = new THREE.Vector3();
const axis = new THREE.Vector3();
const pole = new THREE.Vector3();
const bend = new THREE.Vector3();
const goal = new THREE.Vector3();
const delta = new THREE.Quaternion();
const parent = new THREE.Quaternion();
const before = new THREE.Vector3();
const after = new THREE.Vector3();

function aim(
    bone: THREE.Bone,
    pivot: THREE.Vector3,
    tip: THREE.Vector3,
    target: THREE.Vector3,
) {
    before.subVectors(tip, pivot).normalize();
    after.subVectors(target, pivot).normalize();
    bone.parent?.getWorldQuaternion(parent);
    delta.setFromUnitVectors(before, after).multiply(parent);
    bone.quaternion.premultiply(delta.premultiply(parent.invert())).normalize();
}

export function reachFor(
    bones: Map<string, THREE.Bone>,
    side: 'l' | 'r',
    x: number,
    y: number,
    z: number,
    weight: number,
    facing: THREE.Quaternion,
) {
    const upper = bones.get(`upperarm_${side}`);
    const lower = bones.get(`lowerarm_${side}`);
    const hand = bones.get(`hand_${side}`);
    if (!upper || !lower || !hand || weight <= 0) return;
    upper.getWorldPosition(shoulder);
    lower.getWorldPosition(elbow);
    hand.getWorldPosition(wrist);
    goal.set(x, y, z).lerp(wrist, 1 - weight);
    const a = shoulder.distanceTo(elbow);
    const b = elbow.distanceTo(wrist);
    axis.subVectors(goal, shoulder);
    if (a < 0.0001 || b < 0.0001 || axis.lengthSq() < 1e-10) return;
    const d = THREE.MathUtils.clamp(
        axis.length(),
        Math.abs(a - b) + 0.0001,
        a + b - 0.0001,
    );
    axis.normalize();
    const along = (a * a - b * b + d * d) / (2 * d);
    pole.set(side === 'l' ? 1 : -1, -1, -0.2).applyQuaternion(facing);
    pole.addScaledVector(axis, -pole.dot(axis)).normalize();
    bend.copy(shoulder)
        .addScaledVector(axis, along)
        .addScaledVector(pole, Math.sqrt(Math.max(0, a * a - along * along)));
    goal.copy(shoulder).addScaledVector(axis, d);
    aim(upper, shoulder, elbow, bend);
    lower.getWorldPosition(elbow);
    hand.getWorldPosition(wrist);
    aim(lower, elbow, wrist, goal);
}
