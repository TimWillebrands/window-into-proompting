import type { FaceDoc } from './doc';

const px = (size: number) => ({
    x: (u: number) => (u + 0.5) * size,
    y: (v: number) => (1 - (v + 0.55)) * size,
    s: (u: number) => u * size,
});

export interface FaceFrame {
    open: number;
    talk: number;
    smile: number;
}

function eye(
    ctx: CanvasRenderingContext2D,
    doc: FaceDoc,
    size: number,
    side: 1 | -1,
    frame: FaceFrame,
) {
    const { x, y, s } = px(size);
    const e = doc.eyes;
    const cx = x(0.175 * side);
    const cy = y(-0.05);
    const w = s(0.11 + e.size * 0.045);
    const tall = s(0.07 + e.size * 0.052);
    const h =
        tall *
        (e.shape === 'round' || e.shape === 'wide'
            ? 1.2
            : e.shape === 'droopy'
              ? 0.92
              : 1.02) *
        frame.open *
        (1 - 0.17 * frame.smile);
    const tilt =
        e.shape === 'cat'
            ? 0.3
            : e.shape === 'almond'
              ? 0.15
              : e.shape === 'droopy'
                ? -0.16
                : 0.04;
    ctx.save();
    ctx.translate(cx, cy);
    ctx.scale(side, 1);
    ctx.rotate(-tilt);
    const upperLid = () => {
        ctx.beginPath();
        ctx.moveTo(-w * 0.95, h * 0.1);
        ctx.bezierCurveTo(
            -w * 0.55,
            -h * 1.15,
            w * 0.45,
            -h * 1.15,
            w,
            -h * 0.08,
        );
    };
    const lowerLid = () => {
        ctx.bezierCurveTo(
            w * 0.6,
            h * 0.82,
            -w * 0.5,
            h * 0.92,
            -w * 0.95,
            h * 0.1,
        );
    };
    if (e.shadow) {
        ctx.save();
        ctx.globalAlpha = 0.55;
        ctx.fillStyle = e.shadow;
        ctx.beginPath();
        ctx.ellipse(
            w * 0.1,
            -h * 0.5,
            w * 1.35,
            tall * 1.25,
            0,
            0,
            Math.PI * 2,
        );
        ctx.fill();
        ctx.restore();
    }
    if (frame.open > 0.15) {
        upperLid();
        lowerLid();
        ctx.save();
        ctx.clip();
        ctx.fillStyle = '#fff9f3';
        ctx.fillRect(-w, -h, w * 2, h * 2);
        const r = tall * 0.8;
        const irisX = -w * 0.09;
        const irisY = -tall * 0.12;
        const disc = (x: number, y: number, radius: number, color: string) => {
            ctx.fillStyle = color;
            ctx.beginPath();
            ctx.arc(x, y, radius, 0, Math.PI * 2);
            ctx.fill();
        };
        disc(irisX, irisY, r, e.iris);
        ctx.lineWidth = r * 0.18;
        ctx.strokeStyle = 'rgba(24,12,24,.75)';
        ctx.stroke();
        disc(irisX, irisY + r * 0.25, r * 0.64, 'rgba(255,215,154,.25)');
        disc(irisX, irisY, r * 0.55, '#100e19');
        const shade = ctx.createLinearGradient(0, -h, 0, h * 0.5);
        shade.addColorStop(0, 'rgba(35,15,32,.65)');
        shade.addColorStop(0.76, 'rgba(35,15,32,0)');
        ctx.fillStyle = shade;
        ctx.fillRect(-w, -h, w * 2, h * 2);
        disc(irisX - r * 0.36 * side, irisY - r * 0.34, r * 0.26, '#fffefa');
        disc(irisX + r * 0.47 * side, irisY + r * 0.33, r * 0.125, '#ffefdf');
        ctx.restore();
    }
    const liner = s(0.012 + e.liner * 0.029);
    ctx.strokeStyle = e.linerColor;
    ctx.fillStyle = e.linerColor;
    ctx.lineCap = 'round';
    ctx.lineWidth = liner;
    if (frame.open > 0.15) upperLid();
    else {
        ctx.beginPath();
        ctx.moveTo(-w * 0.95, 0);
        ctx.quadraticCurveTo(0, s(0.03 - 0.105 * frame.smile), w, 0);
    }
    ctx.stroke();
    if (e.wing > 0) {
        ctx.beginPath();
        ctx.moveTo(w * 0.72, -h * 0.52);
        ctx.lineTo(w * (1.2 + e.wing * 0.55), -h * 0.2 - tall * e.wing * 0.7);
        ctx.lineTo(w * 1.0, h * 0.06);
        ctx.closePath();
        ctx.fill();
    }
    if (frame.open > 0.15) {
        ctx.lineWidth = liner * 0.58;
        ctx.globalAlpha = e.liner > 0.4 ? 1 : 0.46;
        ctx.beginPath();
        ctx.moveTo(w, -h * 0.08);
        lowerLid();
        ctx.stroke();
    }
    ctx.restore();
}

function brow(
    ctx: CanvasRenderingContext2D,
    doc: FaceDoc,
    skin: string,
    size: number,
    side: 1 | -1,
    smile: number,
) {
    const { x, y, s } = px(size);
    const b = doc.brows;
    const inner = [x(0.085 * side), y(0.085 + smile * 0.015)];
    const peak = [x(0.2 * side), y(0.118 + b.arch * 0.078 + smile * 0.025)];
    const outer = [x(0.31 * side), y(0.067 + b.arch * 0.035)];
    const w = s(0.014 + b.weight * 0.034);
    ctx.fillStyle = b.color;
    ctx.beginPath();
    ctx.moveTo(inner[0], inner[1] - w * 0.55);
    ctx.quadraticCurveTo(peak[0], peak[1] - w * 0.7, outer[0], outer[1]);
    ctx.quadraticCurveTo(
        peak[0],
        peak[1] + w * 0.5,
        inner[0],
        inner[1] + w * 0.55,
    );
    ctx.closePath();
    ctx.fill();
    if (b.slit && side === 1) {
        ctx.save();
        ctx.translate(x(0.25), y(0.13));
        ctx.rotate(0.25);
        ctx.fillStyle = skin;
        ctx.fillRect(-s(0.009), -s(0.06), s(0.018), s(0.12));
        ctx.restore();
    }
}

function mouth(
    ctx: CanvasRenderingContext2D,
    doc: FaceDoc,
    size: number,
    frame: FaceFrame,
) {
    const { x, y, s } = px(size);
    const m = doc.mouth;
    const w = s(0.083 + m.width * 0.059 + frame.smile * 0.024);
    const curve = s(m.set * 0.034 + frame.smile * 0.048);
    const lip = s(0.01 + m.lips * 0.025);
    const open = frame.talk * s(0.058);
    ctx.save();
    ctx.translate(x(0), y(-0.286));
    ctx.fillStyle = m.color;
    ctx.beginPath();
    ctx.moveTo(-w, -curve);
    ctx.bezierCurveTo(-w * 0.52, -lip, -w * 0.26, -lip * 1.44, 0, -lip * 0.79);
    ctx.bezierCurveTo(w * 0.26, -lip * 1.44, w * 0.52, -lip, w, -curve);
    ctx.bezierCurveTo(
        w * 0.5,
        lip * 1.55 + open,
        -w * 0.5,
        lip * 1.55 + open,
        -w,
        -curve,
    );
    ctx.fill();
    ctx.strokeStyle = 'rgba(59,15,27,.84)';
    ctx.lineWidth = s(0.01);
    ctx.lineCap = 'round';
    ctx.beginPath();
    ctx.moveTo(-w, -curve);
    ctx.quadraticCurveTo(0, curve - open * 0.38, w, -curve);
    if (open > 0) {
        ctx.bezierCurveTo(
            w * 0.45,
            open * 1.22,
            -w * 0.45,
            open * 1.22,
            -w,
            -curve,
        );
        ctx.fillStyle = '#441724';
        ctx.fill();
        ctx.save();
        ctx.clip();
        ctx.fillStyle = '#fff4ea';
        ctx.fillRect(-w * 0.73, -curve - open, w * 1.46, curve + open * 1.22);
        ctx.restore();
    }
    ctx.stroke();
    ctx.strokeStyle = 'rgba(255,221,202,.46)';
    ctx.lineWidth = lip * 0.32;
    const glintY = lip * 0.76 + open * 0.8;
    ctx.beginPath();
    ctx.moveTo(-w * 0.28, glintY);
    ctx.lineTo(w * 0.14, glintY);
    ctx.stroke();
    ctx.restore();
}

const METAL = '#dfe3ea';

function piercings(ctx: CanvasRenderingContext2D, doc: FaceDoc, size: number) {
    const { x, y, s } = px(size);
    const ball = (u: number, v: number, r = 0.011) => {
        ctx.fillStyle = METAL;
        ctx.beginPath();
        ctx.arc(x(u), y(v), s(r), 0, Math.PI * 2);
        ctx.fill();
        ctx.fillStyle = 'rgba(40,40,60,.55)';
        ctx.beginPath();
        ctx.arc(
            x(u) + s(r * 0.3),
            y(v) + s(r * 0.3),
            s(r * 0.45),
            0,
            Math.PI * 2,
        );
        ctx.fill();
    };
    const hoop = (u: number, v: number, r: number) => {
        ctx.strokeStyle = METAL;
        ctx.lineWidth = s(0.008);
        ctx.beginPath();
        ctx.arc(x(u), y(v), s(r), 0, Math.PI * 2);
        ctx.stroke();
    };
    for (const p of doc.piercings ?? [])
        switch (p) {
            case 'brow':
                ball(0.28, 0.13);
                ball(0.31, 0.075);
                break;
            case 'nose':
                ball(0.035, -0.185, 0.009);
                break;
            case 'septum':
                hoop(0, -0.215, 0.018);
                break;
            case 'lip':
                hoop(0.05, -0.325, 0.016);
                break;
            case 'snakebites':
                ball(0.07, -0.335);
                ball(-0.07, -0.335);
                break;
            case 'labret':
                ball(0, -0.36);
                break;
        }
}

function facialHair(ctx: CanvasRenderingContext2D, doc: FaceDoc, size: number) {
    const { x, y, s } = px(size);
    const kind = doc.facialHair;
    if (!kind) return;
    const c = doc.facialHairColor ?? doc.brows.color;
    ctx.fillStyle = c;
    if (kind === 'stubble') {
        const fade = ctx.createLinearGradient(0, y(-0.18), 0, y(-0.46));
        fade.addColorStop(0, `${c}00`);
        fade.addColorStop(1, `${c}62`);
        ctx.fillStyle = fade;
        ctx.fillRect(0, y(-0.18), size, s(0.37));
        return;
    }
    const tache = () => {
        ctx.beginPath();
        ctx.moveTo(x(-0.13), y(-0.27));
        ctx.quadraticCurveTo(x(-0.05), y(-0.21), x(0), y(-0.235));
        ctx.quadraticCurveTo(x(0.05), y(-0.21), x(0.13), y(-0.27));
        ctx.quadraticCurveTo(x(0), y(-0.26), x(-0.13), y(-0.27));
        ctx.fill();
    };
    if (kind === 'moustache') tache();
    if (kind === 'soul-patch') {
        ctx.beginPath();
        ctx.ellipse(x(0), y(-0.355), s(0.025), s(0.03), 0, 0, Math.PI * 2);
        ctx.fill();
    }
    if (kind === 'goatee' || kind === 'beard') {
        tache();
        ctx.beginPath();
        const w = kind === 'beard' ? 0.34 : 0.1;
        ctx.moveTo(x(-w), y(kind === 'beard' ? -0.08 : -0.33));
        ctx.quadraticCurveTo(x(-w * 0.9), y(-0.46), x(0), y(-0.5));
        ctx.quadraticCurveTo(
            x(w * 0.9),
            y(-0.46),
            x(w),
            y(kind === 'beard' ? -0.08 : -0.33),
        );
        ctx.quadraticCurveTo(x(w * 0.55), y(-0.34), x(0.09), y(-0.325));
        ctx.lineTo(x(-0.09), y(-0.325));
        ctx.quadraticCurveTo(
            x(-w * 0.55),
            y(-0.34),
            x(-w),
            y(kind === 'beard' ? -0.08 : -0.33),
        );
        ctx.fill();
    }
}

export function drawFace(
    ctx: CanvasRenderingContext2D,
    doc: FaceDoc,
    skin: string,
    size: number,
    frame: FaceFrame,
    paint?: CanvasImageSource,
) {
    const { x, y, s } = px(size);
    ctx.fillStyle = skin;
    ctx.fillRect(0, 0, size, size);
    const blush = doc.blush ?? '#cf453d';
    for (const side of [1, -1]) {
        const g = ctx.createRadialGradient(
            x(0.222 * side),
            y(-0.163 + frame.smile * 0.02),
            0,
            x(0.222 * side),
            y(-0.163 + frame.smile * 0.02),
            s(0.14),
        );
        g.addColorStop(0, doc.blush ? `${blush}aa` : `${blush}42`);
        g.addColorStop(1, `${blush}00`);
        ctx.fillStyle = g;
        ctx.fillRect(0, 0, size, size);
    }
    ctx.fillStyle = 'rgba(255,222,184,.48)';
    ctx.beginPath();
    ctx.ellipse(x(0), y(-0.147), s(0.018), s(0.011), 0, 0, Math.PI * 2);
    ctx.fill();
    ctx.fillStyle = 'rgba(70,30,20,.32)';
    ctx.beginPath();
    ctx.ellipse(x(0), y(-0.185), s(0.03), s(0.012), 0, 0, Math.PI * 2);
    ctx.fill();
    for (const side of [1, -1] as const) {
        brow(ctx, doc, skin, size, side, frame.smile);
        eye(ctx, doc, size, side, frame);
    }
    if (doc.facialHair === 'stubble') facialHair(ctx, doc, size);
    mouth(ctx, doc, size, frame);
    if (doc.freckles) {
        ctx.fillStyle = 'rgba(110,60,40,.55)';
        for (let i = 0; i < 26 * doc.freckles; i++) {
            const a = i * 2.399;
            const r = 0.06 + (i % 7) * 0.025;
            ctx.beginPath();
            ctx.arc(
                x(Math.cos(a) * r * 1.8),
                y(-0.14 + Math.sin(a) * r * 0.5),
                s(0.0065),
                0,
                Math.PI * 2,
            );
            ctx.fill();
        }
    }
    if (doc.facialHair !== 'stubble') facialHair(ctx, doc, size);
    piercings(ctx, doc, size);
    if (paint) ctx.drawImage(paint, 0, 0, size, size);
}
