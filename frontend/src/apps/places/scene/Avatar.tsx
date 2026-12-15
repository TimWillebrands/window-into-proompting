import { useFrame } from '@react-three/fiber';
import { useEffect, useMemo, useRef } from 'react';
import * as THREE from 'three';
import { SCENE_DETAIL } from '../figure/compile';
import { reachFor } from '../figure/contact';
import { figureDoc } from '../figure/dress';
import { PAIRED, SEATED } from '../figure/moves';
import { setInk, warmupMeshes } from '../figure/object';
import { Puppet } from '../figure/puppet';
import { type Quality, useFigure } from '../figure/runtime';
import type { Look } from '../iso/appearance';
import type { Pt } from '../iso/iso';
import type { Pose } from './motion';
import { pixelGrid, snapToPixel } from './pixel';

export interface AvatarState {
    pose: Pose;
    ground: number;
    asleep: boolean;
    lying: boolean;
    phone: boolean;
    talking: boolean;
    hangout?: string | null;
    partner?: Pt | null;
    watching?: Pt | null;
}

interface Props {
    look: Look;
    isMe: boolean;
    state: () => AvatarState | null;
    onClick?: () => void;
    children?: React.ReactNode;
}

export const SCENE_QUALITY: Quality = {
    ...SCENE_DETAIL,
    cloth: 512,
    face: 256,
};

const INK = 1.1;
const WALK_SPEED = 2.1;
const BLINK_EVERY = 4.2;
const SEAT_EDGE = 0.2;

const buffer = new THREE.Vector2();

const EIGHTH = Math.PI / 4;

const turnTo = (from: number, to: number, k: number) => {
    let d = to - from;
    while (d > Math.PI) d -= Math.PI * 2;
    while (d < -Math.PI) d += Math.PI * 2;
    return from + d * k;
};

const meRing = new THREE.RingGeometry(0.32, 0.4, 24);
const meRingMat = new THREE.MeshBasicMaterial({
    color: '#3b82f6',
    transparent: true,
    opacity: 0.8,
});
const blob = new THREE.CircleGeometry(0.24, 16);
const blobMat = new THREE.MeshBasicMaterial({
    color: '#000000',
    transparent: true,
    opacity: 0.18,
    depthWrite: false,
});
const phoneGeo = new THREE.BoxGeometry(0.028, 0.062, 0.008);
const phoneMat = new THREE.MeshBasicMaterial({ color: '#9cc7ff' });

export const avatarMaterials = (): THREE.Material[] => [
    meRingMat,
    blobMat,
    phoneMat,
];

export function AvatarWarmup() {
    const group = useMemo(() => warmupMeshes(), []);
    return <primitive object={group} scale={0.0001} />;
}

function animation(
    s: AvatarState,
    named: string | null,
    seated: boolean,
    side: number,
) {
    const { pose } = s;
    if (pose.moving) return 'walk';
    if (s.asleep) return 'sleep';
    if (s.lying || named === 'lie') return 'lie';
    if (named === 'hold-hands')
        return side > 0 ? 'hold-hands-l' : 'hold-hands-r';
    if (named) return named;
    if (seated) return s.phone ? 'sit-phone' : s.talking ? 'sit-talk' : 'sit';
    if (s.phone) return 'phone';
    return s.talking ? 'talk' : 'stand';
}

export default function Avatar({
    look,
    isMe,
    state,
    onClick,
    children,
}: Props) {
    const root = useRef<THREE.Group>(null);
    const doc = useMemo(() => figureDoc(look), [look]);
    const figure = useFigure(doc, SCENE_QUALITY);
    const puppet = useRef<Puppet | null>(null);
    const facing = useRef(0);
    const height = useRef(0);
    const offset = useMemo(() => new THREE.Vector2(), []);
    const contact = useMemo(() => new THREE.Vector3(), []);
    const orientation = useMemo(() => new THREE.Quaternion(), []);
    const phone = useRef<THREE.Mesh | null>(null);
    const seed = useMemo(() => Math.random() * 10, []);

    useEffect(() => {
        if (!figure) return;
        const p = new Puppet(figure, doc);
        puppet.current = p;
        const hand = figure.byName.get('hand_r');
        const held = new THREE.Mesh(phoneGeo, phoneMat);
        held.position.set(0.01, 0.07, 0.03);
        held.visible = false;
        hand?.add(held);
        phone.current = held;
        return () => {
            p.dispose();
            hand?.remove(held);
            puppet.current = null;
        };
    }, [figure, doc]);

    useFrame(({ clock, gl }, dt) => {
        const s = state();
        const g = root.current;
        if (!g) return;
        g.visible = !!s;
        if (!s) return;
        const t = clock.elapsedTime + seed;
        const { pose } = s;
        const moving = pose.moving;
        const named = !moving && !s.asleep ? (s.hangout ?? null) : null;
        const lying = !moving && (s.lying || named === 'lie');
        const seat = pose.slot?.seat ? pose.slot.h : undefined;
        const sitting =
            !moving &&
            !lying &&
            (seat !== undefined || (named !== null && SEATED.has(named)));

        let target = facing.current;
        const paired = named !== null && PAIRED.has(named);
        const partner = paired || named === 'cheer' ? s.partner : null;
        let side = 1;
        if (moving && pose.toward) {
            const dx = pose.toward.x - pose.tile.x;
            const dz = pose.toward.y - pose.tile.y;
            if (Math.abs(dx) + Math.abs(dz) > 0.001)
                target = Math.atan2(dx, dz);
        } else if (partner) {
            const dx = partner.x - pose.tile.x;
            const dz = partner.y - pose.tile.y;
            const to = Math.atan2(dx, dz);
            target =
                named === 'hold-hands'
                    ? Math.sin(to + Math.PI / 2) + Math.cos(to + Math.PI / 2) >=
                      0
                        ? to + Math.PI / 2
                        : to - Math.PI / 2
                    : to;
            side = Math.cos(target) * dx - Math.sin(target) * dz;
        } else if (named === 'strike' || named === 'bow' || named === 'wave') {
            target = EIGHTH;
        } else if (s.watching && !named && !sitting && !lying && !s.phone) {
            target = Math.atan2(
                s.watching.x - pose.tile.x,
                s.watching.y - pose.tile.y,
            );
        } else if (pose.slot?.face !== undefined)
            target = (pose.slot.face * Math.PI) / 2;
        facing.current = turnTo(
            facing.current,
            target,
            1 - Math.exp(-dt * (moving ? 22 : 10)),
        );
        const f = partner
            ? facing.current
            : Math.round(facing.current / EIGHTH) * EIGHTH;

        const p = puppet.current;
        const name = animation(s, named, sitting && seat !== undefined, side);
        p?.play(name, moving ? 0.14 : 0.3, moving ? WALK_SPEED : 1);
        const sampled = p?.tick(
            dt,
            paired || named === 'dance'
                ? clock.elapsedTime
                : name === 'stand' || name === 'talk'
                  ? t
                  : undefined,
        );

        let x = pose.tile.x + 0.5;
        let z = pose.tile.y + 0.5;
        let y = s.ground + (figure?.lift ?? 0);
        if (sitting && p) {
            const hips = seat ?? s.ground + (named === 'perch' ? 0.5 : 0.1);
            y = hips - p.hips(name) + 0.06;
            const forward =
                p.reach(name) + (seat === undefined ? 0 : SEAT_EDGE);
            x += Math.sin(f) * forward;
            z += Math.cos(f) * forward;
        }
        if (lying) {
            if (seat !== undefined) {
                y = seat + 0.12;
                x += Math.sin(f) * 0.9;
                z += Math.cos(f) * 0.9;
            } else {
                y = s.ground + 0.15;
                x += Math.sin(f) * 0.5;
                z += Math.cos(f) * 0.5;
            }
        }
        const near =
            partner &&
            paired &&
            Math.abs(
                Math.hypot(partner.x - pose.tile.x, partner.y - pose.tile.y) -
                    1,
            ) < 0.01;
        const gap =
            named === 'hug'
                ? 0.31
                : named === 'slow-dance'
                  ? 0.4
                  : named === 'hold-hands'
                    ? 0.79
                    : 0.62;
        const close = near && partner ? (1 - gap) / 2 : 0;
        const ease = moving ? 1 : 1 - Math.exp(-10 * dt);
        offset.x +=
            (close * ((partner?.x ?? pose.tile.x) - pose.tile.x) - offset.x) *
            ease;
        offset.y +=
            (close * ((partner?.y ?? pose.tile.y) - pose.tile.y) - offset.y) *
            ease;
        x += offset.x;
        z += offset.y;
        if (moving || Math.abs(height.current - y) > 1) height.current = y;
        else
            height.current +=
                (y - height.current) * (1 - Math.exp(-Math.min(dt, 0.1) * 8));

        g.position.set(x, height.current, z);
        snapToPixel(gl, g);
        g.rotation.set(0, f, 0);
        if (figure) figure.group.rotation.x = lying ? -Math.PI / 2 : 0;
        if (
            sampled &&
            near &&
            partner &&
            figure &&
            p &&
            (named === 'high-five' || named === 'hold-hands')
        ) {
            const five = named === 'high-five';
            const weight = five
                ? THREE.MathUtils.smoothstep(p.phase, 0.19, 0.32) *
                  (1 - THREE.MathUtils.smoothstep(p.phase, 0.4, 0.52))
                : Math.min(1, offset.length() / 0.1);
            const inset = five ? 0.035 : 0.022;
            contact.set(
                (pose.tile.x + partner.x + 1) / 2 +
                    (pose.tile.x - partner.x) * inset,
                s.ground + (five ? 1.1 : 0.68),
                (pose.tile.y + partner.y + 1) / 2 +
                    (pose.tile.y - partner.y) * inset,
            );
            g.parent?.localToWorld(contact);
            reachFor(
                figure.byName,
                five || side < 0 ? 'r' : 'l',
                contact.x,
                contact.y,
                contact.z,
                weight,
                g.getWorldQuaternion(orientation),
            );
        }
        if (phone.current) phone.current.visible = s.phone && !lying && !named;

        const blinking = (t / BLINK_EVERY) % 1 < 0.035 || s.asleep;
        const speaking = s.talking && !s.asleep;
        const col = blinking
            ? 1
            : speaking
              ? Math.sin(t * 14) > 0.2
                  ? 3
                  : Math.sin(t * 9) > 0
                    ? 2
                    : 0
              : 0;
        figure?.face(
            col,
            named === 'dance' ||
                named === 'strike' ||
                named === 'cheer' ||
                named === 'wave' ||
                named === 'bow' ||
                named === 'hug' ||
                named === 'slow-dance' ||
                named === 'high-five',
        );

        const grid = pixelGrid(gl);
        if (grid) setInk(INK, grid.width, grid.height);
        else {
            gl.getDrawingBufferSize(buffer);
            setInk(INK, buffer.x, buffer.y);
        }
    });

    return (
        // biome-ignore lint/a11y/noStaticElementInteractions: a three.js group, not DOM
        <group
            ref={root}
            visible={false}
            onClick={(e) => {
                e.stopPropagation();
                onClick?.();
            }}
        >
            {isMe ? (
                <mesh
                    rotation={[-Math.PI / 2, 0, 0]}
                    position={[0, 0.02, 0]}
                    geometry={meRing}
                    material={meRingMat}
                />
            ) : null}
            <mesh
                rotation={[-Math.PI / 2, 0, 0]}
                position={[0, 0.01, 0]}
                geometry={blob}
                material={blobMat}
            />
            {figure ? <primitive object={figure.group} /> : null}
            {children}
        </group>
    );
}
