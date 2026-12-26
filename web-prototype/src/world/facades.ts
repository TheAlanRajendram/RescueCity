import type { Scene, Texture } from "@babylonjs/core";
import { Rng } from "../core/rng";
import { FACADE_TILE, canvasTexture, makeCanvas, noise, normalTexture, type FacadeKind } from "./textures";

/** Diffuse, reflectivity mask (specular), normal and night-light textures sharing one facade layout. */
export interface FacadeSet {
  albedo: Texture;
  mask: Texture;
  normal: Texture;
  /** Covers NIGHT_TILES x NIGHT_TILES facade tiles so lit windows don't repeat every tile. */
  night: Texture;
}

export const NIGHT_TILES = 4;
const S = 512;

interface Rect {
  x: number;
  y: number;
  w: number;
  h: number;
  floor: number;
}

type Fill = string | CanvasGradient;

class FacadePainter {
  readonly a: CanvasRenderingContext2D;
  readonly hgt: CanvasRenderingContext2D;
  readonly m: CanvasRenderingContext2D;
  readonly sx: number;
  readonly sy: number;
  readonly wins: Rect[] = [];

  constructor(
    a: CanvasRenderingContext2D,
    readonly tw: number,
    readonly th: number,
  ) {
    this.a = a;
    this.hgt = makeCanvas(S);
    this.m = makeCanvas(S);
    this.sx = S / tw;
    this.sy = S / th;
  }

  /** Paints a rectangle (meters, y from the top) into albedo/height/mask; pass -1 to skip a layer. */
  rect(x: number, y: number, w: number, h: number, fill: Fill | null, height = -1, mask = -1) {
    const X = x * this.sx;
    const Y = y * this.sy;
    const W = w * this.sx;
    const H = h * this.sy;
    if (fill) {
      this.a.fillStyle = fill;
      this.a.fillRect(X, Y, W, H);
    }
    if (height >= 0) {
      const v = Math.round(height * 255);
      this.hgt.fillStyle = `rgb(${v},${v},${v})`;
      this.hgt.fillRect(X, Y, W, H);
    }
    if (mask >= 0) {
      const v = Math.round(mask * 255);
      this.m.fillStyle = `rgb(${v},${v},${v})`;
      this.m.fillRect(X, Y, W, H);
    }
  }

  vgrad(y: number, h: number, stops: [number, string][]): CanvasGradient {
    const g = this.a.createLinearGradient(0, y * this.sy, 0, (y + h) * this.sy);
    for (const [t, c] of stops) g.addColorStop(t, c);
    return g;
  }

  window(
    x: number, y: number, w: number, h: number, floor: number,
    o: { frame: string; glass?: [string, string, string]; mullions?: number; transom?: number; sill?: string; lintel?: string; recess?: number },
  ) {
    const recess = o.recess ?? 0.07;
    if (recess > 0) this.rect(x - recess, y - recess, w + recess * 2, h + recess * 2, "rgba(0,0,0,0.22)", 0.35, -1);
    if (o.lintel) this.rect(x - 0.12, y - 0.26, w + 0.24, 0.22, o.lintel, 0.85, 0.04);
    this.rect(x, y, w, h, o.frame, 0.5, 0.25);
    const f = 0.07;
    const [g0, g1, g2] = o.glass ?? ["#6f93b3", "#2d4a66", "#1a2a3c"];
    this.rect(x + f, y + f, w - f * 2, h - f * 2, this.vgrad(y + f, h - f * 2, [[0, g0], [0.55, g1], [1, g2]]), 0.18, 0.82);
    // Ambient occlusion under the lintel and a soft sky glint.
    this.rect(x + f, y + f, w - f * 2, (h - f * 2) * 0.22, this.vgrad(y + f, (h - f * 2) * 0.22, [[0, "rgba(0,0,0,0.35)"], [1, "rgba(0,0,0,0)"]]));
    this.a.save();
    this.a.beginPath();
    this.a.rect((x + f) * this.sx, (y + f) * this.sy, (w - f * 2) * this.sx, (h - f * 2) * this.sy);
    this.a.clip();
    this.a.fillStyle = "rgba(255,255,255,0.10)";
    this.a.beginPath();
    const bx = (x + w * 0.15) * this.sx;
    this.a.moveTo(bx, (y + h) * this.sy);
    this.a.lineTo(bx + w * 0.25 * this.sx, (y + h) * this.sy);
    this.a.lineTo(bx + w * 0.6 * this.sx, y * this.sy);
    this.a.lineTo(bx + w * 0.35 * this.sx, y * this.sy);
    this.a.fill();
    this.a.restore();
    const mullions = o.mullions ?? 0;
    for (let k = 1; k <= mullions; k++) {
      const mx = x + (w * k) / (mullions + 1);
      this.rect(mx - 0.035, y, 0.07, h, o.frame, 0.5, 0.25);
    }
    if (o.transom !== undefined) this.rect(x, y + o.transom, w, 0.06, o.frame, 0.5, 0.25);
    if (o.sill) {
      this.rect(x - 0.12, y + h, w + 0.24, 0.1, o.sill, 0.9, 0.05);
      this.rect(x - 0.1, y + h + 0.1, w + 0.2, 0.1, "rgba(0,0,0,0.18)", 0.45, -1);
    }
    this.wins.push({ x: x + f, y: y + f, w: w - f * 2, h: h - f * 2, floor });
  }
}

function paint(kind: FacadeKind, p: FacadePainter, rng: Rng) {
  const { tw, th, a } = p;
  switch (kind) {
    case "tower": {
      p.rect(0, 0, tw, th, "#e4e9ee", 0.6, 0.15);
      for (let f = 0; f < 2; f++) {
        const fy = f * 3.5;
        p.rect(0, fy, tw, 0.95, p.vgrad(fy, 0.95, [[0, "#e9eef2"], [1, "#d3dae1"]]), 0.6, 0.18);
        p.rect(0, fy + 0.95, tw, 0.05, "rgba(0,0,0,0.35)", 0.4, -1);
        for (let k = 0; k < 4; k++) {
          const x = k * 2 + 0.08;
          p.window(x, fy + 1.0, 1.84, 2.5, f, { frame: "#aeb9c4", glass: ["#7fa3c2", "#335677", "#1b3149"], recess: 0 });
          // Ceiling line of the office inside.
          p.rect(x + 0.1, fy + 1.2, 1.64, 0.04, "rgba(200,220,240,0.12)");
        }
      }
      for (let k = 0; k <= 4; k++) p.rect(k * 2 - 0.08, 0, 0.16, th, "#c2ccd5", 0.95, 0.35);
      break;
    }
    case "office":
    case "station": {
      const station = kind === "station";
      p.rect(0, 0, tw, th, station ? "#f2f4f6" : "#ece6dc", 0.6, 0.04);
      noise(a, S, rng, 0.04, 5000, 3);
      for (let y = 0.7; y < th; y += station ? 3.5 : 0.7) p.rect(0, y, tw, 0.03, "rgba(0,0,0,0.07)", 0.5, -1);
      if (station) for (let x = 0; x < tw; x += tw / 3) p.rect(x, 0, 0.03, th, "rgba(0,0,0,0.07)", 0.5, -1);
      for (let f = 0; f < 2; f++) {
        const fy = f * 3.5;
        p.rect(0, fy, tw, 0.22, station ? "#ffffff" : "#f7f3ec", 0.88, 0.05);
        p.rect(0, fy + 0.22, tw, 0.08, "rgba(0,0,0,0.16)", 0.45, -1);
        for (let k = 0; k < 3; k++) {
          const cw = tw / 3;
          if (station) p.window(k * cw + 0.33, fy + 0.75, 2.0, 2.25, f, { frame: "#3d5a80", mullions: 1, sill: "#ffffff" });
          else p.window(k * cw + 0.48, fy + 0.85, 1.7, 2.05, f, { frame: "#5a636d", mullions: 1, transom: 0.55, sill: "#f4f1ea", lintel: "#f1ece4" });
        }
      }
      break;
    }
    case "shop": {
      p.rect(0, 0, tw, th, "#efe9e2", 0.4, 0.03);
      const bh = 6;
      const bw = 20;
      for (let y = 0, row = 0; y < S; y += bh + 1, row++) {
        for (let x = row % 2 ? -bw / 2 : 0; x < S; x += bw + 2) {
          const v = rng.int(214, 246);
          a.fillStyle = `rgb(${v},${v - rng.int(4, 12)},${v - rng.int(10, 22)})`;
          a.fillRect(x, y, bw, bh);
          const hv = rng.int(150, 175);
          p.hgt.fillStyle = `rgb(${hv},${hv},${hv})`;
          p.hgt.fillRect(x, y, bw, bh);
        }
      }
      noise(a, S, rng, 0.05, 4000, 2);
      for (let f = 0; f < 2; f++) {
        const fy = f * 3.2;
        p.rect(0, fy + 3.05, tw, 0.15, "#f3eee6", 0.85, 0.04);
        for (let k = 0; k < 2; k++) {
          p.window(k * 4 + 1.2, fy + 0.8, 1.6, 1.85, f, { frame: "#f5f3ee", mullions: 1, transom: 0.45, sill: "#efe8dc", lintel: "#efe8dc" });
        }
      }
      break;
    }
    case "house": {
      p.rect(0, 0, tw, th, "#f6f2ec", 0.5, 0.03);
      for (let y = 0; y < th; y += 0.2) {
        p.rect(0, y, tw, 0.2, p.vgrad(y, 0.2, [[0, "rgba(0,0,0,0.16)"], [0.18, "rgba(0,0,0,0.02)"], [1, "rgba(255,255,255,0.05)"]]));
        const g = p.hgt.createLinearGradient(0, y * p.sy, 0, (y + 0.2) * p.sy);
        g.addColorStop(0, "rgb(70,70,70)");
        g.addColorStop(1, "rgb(170,170,170)");
        p.hgt.fillStyle = g;
        p.hgt.fillRect(0, y * p.sy, S, 0.2 * p.sy);
      }
      for (let f = 0; f < 2; f++) {
        const fy = f * 3;
        for (let k = 0; k < 2; k++) {
          const x = k * 3.5 + 1.15;
          const y = fy + 0.8;
          for (const sx of [x - 0.55, x + 1.33]) {
            p.rect(sx, y, 0.42, 1.4, "#8d97a6", 0.7, 0.05);
            for (let s = y + 0.1; s < y + 1.35; s += 0.12) p.rect(sx + 0.05, s, 0.32, 0.04, "rgba(0,0,0,0.18)", 0.55, -1);
          }
          p.window(x, y, 1.2, 1.4, f, { frame: "#ffffff", mullions: 1, transom: 0.66, sill: "#ffffff", recess: 0.05 });
        }
      }
      break;
    }
    case "warehouse": {
      p.rect(0, 0, tw, th, "#dcdcd6", 0.5, 0.1);
      const period = 0.3 * p.sx;
      for (let x = 0; x < S; x += 1) {
        const t = Math.sin((x / period) * Math.PI * 2);
        a.fillStyle = t > 0 ? `rgba(255,255,255,${t * 0.12})` : `rgba(0,0,0,${-t * 0.14})`;
        a.fillRect(x, 0, 1, S);
        const hv = Math.round(128 + t * 90);
        p.hgt.fillStyle = `rgb(${hv},${hv},${hv})`;
        p.hgt.fillRect(x, 0, 1, S);
      }
      p.rect(0, th - 2.2, tw, 2.2, p.vgrad(th - 2.2, 2.2, [[0, "rgba(60,55,50,0)"], [1, "rgba(60,55,50,0.25)"]]));
      for (let x = 0; x < tw; x += 1.5) {
        p.window(x + 0.1, 1.1, 1.3, 0.8, 0, { frame: "#6f777f", glass: ["#8fb1c8", "#4e6f88", "#30485e"], recess: 0.04 });
      }
      // Roller door + personnel door.
      p.rect(3.0, th - 5.2, 6.0, 5.2, "#58626c", 0.75, 0.15);
      for (let y = th - 4.95; y < th; y += 0.16) {
        p.rect(3.25, y, 5.5, 0.16, p.vgrad(y, 0.16, [[0, "#d4d8dc"], [1, "#a9b0b8"]]), 0.6, 0.1);
        p.rect(3.25, y + 0.14, 5.5, 0.02, null, 0.3, -1);
      }
      for (let y = th - 5.2; y < th; y += 0.5) {
        p.rect(2.75, y, 0.25, 0.25, "#f2c230", 0.8, 0.05);
        p.rect(2.75, y + 0.25, 0.25, 0.25, "#2b2b2b", 0.8, 0.05);
      }
      p.rect(10.2, th - 2.3, 1.1, 2.3, "#5f6c79", 0.7, 0.1);
      p.rect(10.95, th - 1.25, 0.12, 0.05, "#dddddd", 0.9, 0.4);
      break;
    }
  }
}

const NIGHT_COLORS = ["#ffd387", "#ffd387", "#ffc970", "#fff0d2", "#fff0d2", "#cfe6ff", "#ffe2b0"];

export function facadeSet(scene: Scene, kind: FacadeKind): FacadeSet {
  const [tw, th] = FACADE_TILE[kind];
  const rng = new Rng(kind.length * 977 + kind.charCodeAt(0));
  let painter!: FacadePainter;
  const albedo = canvasTexture(scene, `facade-${kind}`, S, (ctx) => {
    painter = new FacadePainter(ctx, tw, th);
    painter.m.fillStyle = "#000";
    painter.m.fillRect(0, 0, S, S);
    painter.hgt.fillStyle = "#808080";
    painter.hgt.fillRect(0, 0, S, S);
    paint(kind, painter, rng);
    // Soft grime streaks for a lived-in look.
    for (let i = 0; i < 10; i++) {
      const x = rng.range(0, S);
      const w = rng.range(8, 40);
      const g = ctx.createLinearGradient(0, 0, 0, S);
      g.addColorStop(0, "rgba(60,55,50,0.05)");
      g.addColorStop(1, "rgba(60,55,50,0)");
      ctx.fillStyle = g;
      ctx.fillRect(x, 0, w, S);
    }
  });
  const maskCtx = painter.m;
  const mask = canvasTexture(scene, `facade-${kind}-mask`, S, (ctx) => ctx.drawImage(maskCtx.canvas, 0, 0));
  const normal = normalTexture(scene, `facade-${kind}-normal`, painter.hgt, kind === "warehouse" ? 2.5 : 4);

  const N = 1024;
  const cell = N / NIGHT_TILES;
  const nrng = new Rng(kind.length * 131 + 7);
  const lit = kind === "tower" ? 0.5 : kind === "warehouse" ? 0.3 : kind === "house" ? 0.55 : 0.45;
  const night = canvasTexture(scene, `facade-night-${kind}`, N, (ctx) => {
    ctx.fillStyle = "#000";
    ctx.fillRect(0, 0, N, N);
    for (let ty = 0; ty < NIGHT_TILES; ty++) {
      for (let tx = 0; tx < NIGHT_TILES; tx++) {
        // Whole office floors tend to be lit together.
        const floorLit = [nrng.next(), nrng.next()];
        const floorColor = [nrng.pick(NIGHT_COLORS), nrng.pick(NIGHT_COLORS)];
        for (const r of painter.wins) {
          const on = kind === "tower" ? floorLit[r.floor] < lit && nrng.chance(0.85) : nrng.chance(lit);
          if (!on) continue;
          const X = tx * cell + (r.x / tw) * cell;
          const Y = ty * cell + (r.y / th) * cell;
          const W = (r.w / tw) * cell;
          const H = (r.h / th) * cell;
          const col = kind === "tower" ? floorColor[r.floor] : nrng.pick(NIGHT_COLORS);
          const bright = nrng.range(0.55, 1);
          const g = ctx.createLinearGradient(0, Y, 0, Y + H);
          g.addColorStop(0, col);
          g.addColorStop(1, `rgba(120,80,40,${0.9 * bright})`);
          ctx.globalAlpha = bright;
          ctx.fillStyle = g;
          ctx.fillRect(X, Y, W, H);
          if (kind !== "tower" && kind !== "warehouse" && nrng.chance(0.35)) {
            // Curtains at the sides.
            ctx.fillStyle = "rgba(0,0,0,0.45)";
            ctx.fillRect(X, Y, W * 0.22, H);
            ctx.fillRect(X + W * 0.78, Y, W * 0.22, H);
          }
          ctx.globalAlpha = 1;
        }
      }
    }
  });
  night.uScale = 1 / NIGHT_TILES;
  night.vScale = 1 / NIGHT_TILES;
  return { albedo, mask, normal, night };
}

// ------------------------------------------------------------------ storefronts

/** Rows in the storefront atlas: 0-2 shops, 3 office/tower lobby. One module = 6 m wide, 4.4 m tall. */
export const STOREFRONT_ROWS = 4;
export const STOREFRONT_MODULE = 6;
export const STOREFRONT_H = 4.4;

export interface StorefrontSet {
  albedo: Texture;
  mask: Texture;
  night: Texture;
}

export function storefrontSet(scene: Scene): StorefrontSet {
  const W = 1024;
  const RH = 256;
  const sx = W / STOREFRONT_MODULE;
  const sy = RH / STOREFRONT_H;
  const mask = makeCanvas(W, RH * STOREFRONT_ROWS);
  const nightC = makeCanvas(W, RH * STOREFRONT_ROWS);
  nightC.fillStyle = "#000";
  nightC.fillRect(0, 0, W, RH * STOREFRONT_ROWS);
  mask.fillStyle = "#000";
  mask.fillRect(0, 0, W, RH * STOREFRONT_ROWS);
  const rng = new Rng(808);
  const interiors = [
    { wall: "#f6dfbc", items: ["#c98a4b", "#e9b872", "#a0522d", "#f3d08f", "#ffffff"], round: true, light: "#ffd9a0" },
    { wall: "#dcecff", items: ["#ff5a5a", "#ffd23f", "#3fa9f5", "#7bd389", "#b18cff"], round: false, light: "#fff4dc" },
    { wall: "#e6f2df", items: ["#2f8f4e", "#f28cb1", "#ffe066", "#6c9bd2", "#ffffff"], round: true, light: "#fff0c8" },
  ];
  const albedo = canvasTexture(scene, "storefront", [W, RH * STOREFRONT_ROWS], (ctx) => {
    const R = (row: number, x: number, y: number, w: number, h: number, fill: string | CanvasGradient, m = -1, nightFill: string | null = null) => {
      const X = x * sx;
      const Y = row * RH + y * sy;
      ctx.fillStyle = fill;
      ctx.fillRect(X, Y, w * sx, h * sy);
      if (m >= 0) {
        const v = Math.round(m * 255);
        mask.fillStyle = `rgb(${v},${v},${v})`;
        mask.fillRect(X, Y, w * sx, h * sy);
      }
      if (nightFill) {
        nightC.fillStyle = nightFill;
        nightC.fillRect(X, Y, w * sx, h * sy);
      }
    };
    for (let row = 0; row < STOREFRONT_ROWS; row++) {
      const lobby = row === 3;
      R(row, 0, 0, 6, 4.4, "#d8d2c8", 0.05);
      // Fascia (sign band) or granite band for lobbies.
      R(row, 0, 0, 6, 1.0, lobby ? "#4a4f57" : "#f7f5f0", lobby ? 0.4 : 0.05);
      R(row, 0, 0.94, 6, 0.06, "#3b3f45", 0.3);
      if (lobby) {
        for (let k = 0; k < 4; k++) {
          const x = k * 1.5 + 0.06;
          const g = ctx.createLinearGradient(0, row * RH + 1.05 * sy, 0, row * RH + 4.4 * sy);
          g.addColorStop(0, "#5d7790");
          g.addColorStop(0.4, "#c9d3d8");
          g.addColorStop(0.42, "#8a8478");
          g.addColorStop(1, "#b7ad9a");
          R(row, x, 1.05, 1.38, 3.35, g, 0.75, "#fff1d6");
          R(row, x + 0.1, 3.2, 1.2, 0.5, "#6b5b4b");
        }
        for (let k = 0; k <= 4; k++) R(row, k * 1.5 - 0.04, 1.0, 0.08, 3.4, "#2f353c", 0.4);
        // Revolving door hint.
        R(row, 2.4, 2.0, 1.2, 2.4, "rgba(30,40,50,0.35)", 0.5);
        R(row, 2.97, 2.0, 0.06, 2.4, "#2f353c", 0.4);
        continue;
      }
      const it = interiors[row];
      R(row, 0, 1.0, 0.35, 3.4, "#cfc8bc", 0.05);
      R(row, 5.65, 1.0, 0.35, 3.4, "#cfc8bc", 0.05);
      // Display window with a cosy interior.
      const wx = 0.45;
      const wy = 1.15;
      const ww = 3.5;
      const wh = 2.8;
      R(row, wx - 0.06, wy - 0.06, ww + 0.12, wh + 0.12, "#2f3a44", 0.4);
      R(row, wx, wy, ww, wh, it.wall, 0.7, it.light);
      for (let s = 0; s < 3; s++) {
        const shelfY = wy + 0.7 + s * 0.75;
        R(row, wx + 0.15, shelfY, ww - 0.3, 0.06, "#8a6a4a", -1, "#a07040");
        for (let i = 0; i < 7; i++) {
          const col = rng.pick(it.items);
          ctx.fillStyle = col;
          nightC.fillStyle = col;
          const ix = (wx + 0.3 + i * 0.45 + rng.range(-0.05, 0.05)) * sx;
          const iy = row * RH + shelfY * sy;
          const r = rng.range(0.1, 0.17) * sy;
          if (it.round) {
            for (const c of [ctx, nightC]) {
              c.beginPath();
              c.arc(ix, iy - r, r, 0, Math.PI * 2);
              c.fill();
            }
          } else {
            ctx.fillRect(ix - r, iy - r * 2.2, r * 1.6, r * 2.2);
            nightC.fillRect(ix - r, iy - r * 2.2, r * 1.6, r * 2.2);
          }
        }
      }
      const glint = ctx.createLinearGradient(wx * sx, 0, (wx + ww) * sx, 0);
      glint.addColorStop(0, "rgba(255,255,255,0.18)");
      glint.addColorStop(0.3, "rgba(255,255,255,0.0)");
      glint.addColorStop(0.7, "rgba(255,255,255,0.08)");
      glint.addColorStop(1, "rgba(255,255,255,0.0)");
      R(row, wx, wy, ww, wh, glint);
      R(row, wx, wy, ww, 0.3, "rgba(0,0,0,0.25)");
      R(row, wx - 0.06, wy + wh + 0.06, ww + 0.12, 0.4 - 0.06, "#3a434c", 0.2);
      // Glass door.
      R(row, 4.2, 1.35, 1.35, 3.05, "#2f3a44", 0.4);
      R(row, 4.3, 1.45, 1.15, 2.95, "#56718a", 0.7, it.light);
      R(row, 4.3, 1.45, 1.15, 0.5, "rgba(0,0,0,0.25)");
      R(row, 5.25, 2.7, 0.06, 0.6, "#d9d9d9", 0.6);
      R(row, 4.3, 4.1, 1.15, 0.3, "#2f3a44", 0.3);
    }
  });
  const maskTex = canvasTexture(scene, "storefront-mask", [W, RH * STOREFRONT_ROWS], (ctx) => ctx.drawImage(mask.canvas, 0, 0));
  const night = canvasTexture(scene, "storefront-night", [W, RH * STOREFRONT_ROWS], (ctx) => ctx.drawImage(nightC.canvas, 0, 0));
  return { albedo, mask: maskTex, night };
}

// ------------------------------------------------------------------ shop signs & billboards

export const SHOP_NAMES: [string, string, string][] = [
  ["Sunny Bakery", "#f39c12", "sun"],
  ["Pixel Toys", "#8e44ad", "star"],
  ["Happy Paws Pets", "#16a085", "paw"],
  ["Comet Comics", "#2c3e91", "star"],
  ["Bubble Tea", "#e86fa0", "circle"],
  ["Rocket Pizza", "#c0392b", "circle"],
  ["Green Leaf Market", "#27ae60", "leaf"],
  ["Bookworm Books", "#6d4c41", "book"],
  ["Choco Moon", "#5d4037", "moon"],
  ["Zoom Bikes", "#2980b9", "circle"],
  ["Star Burger", "#e67e22", "star"],
  ["Igloo Ice Cream", "#3fa7d6", "circle"],
  ["Puzzle Palace", "#7d3c98", "square"],
  ["Rainbow Paints", "#e74c3c", "sun"],
  ["Moon Pie Diner", "#34495e", "moon"],
  ["Tiny Tunes Music", "#d35400", "circle"],
  ["Sprout Garden", "#43a047", "leaf"],
  ["Dino Fossil Shop", "#827717", "star"],
  ["Splash Swim", "#0097a7", "circle"],
  ["Cosmo Cafe", "#6a1b9a", "star"],
  ["Kite Corner", "#ef6c00", "square"],
  ["Fresh Fruits", "#689f38", "circle"],
  ["Bright Smiles Dentist", "#00acc1", "star"],
  ["Hop Sneakers", "#e53935", "square"],
  ["Cloud Nine Hats", "#5c6bc0", "circle"],
  ["Paper Planes", "#00897b", "square"],
  ["Lucky Laundry", "#1e88e5", "circle"],
  ["Sweet Pea Florist", "#d81b60", "leaf"],
  ["Gizmo Gadgets", "#455a64", "square"],
  ["Pancake Planet", "#f9a825", "circle"],
  ["Story Time Library", "#8d6e63", "book"],
  ["Doodle Art Supply", "#ab47bc", "star"],
];
export const SIGN_COLS = 2;
export const SIGN_ROWS = 16;

function icon(ctx: CanvasRenderingContext2D, kind: string, x: number, y: number, r: number) {
  ctx.fillStyle = "#ffffff";
  ctx.beginPath();
  switch (kind) {
    case "star":
      for (let i = 0; i < 10; i++) {
        const a = (i / 10) * Math.PI * 2 - Math.PI / 2;
        const rr = i % 2 ? r * 0.45 : r;
        ctx.lineTo(x + Math.cos(a) * rr, y + Math.sin(a) * rr);
      }
      break;
    case "sun":
      ctx.arc(x, y, r * 0.55, 0, Math.PI * 2);
      ctx.fill();
      ctx.strokeStyle = "#ffffff";
      ctx.lineWidth = 3;
      for (let i = 0; i < 8; i++) {
        const a = (i / 8) * Math.PI * 2;
        ctx.moveTo(x + Math.cos(a) * r * 0.7, y + Math.sin(a) * r * 0.7);
        ctx.lineTo(x + Math.cos(a) * r, y + Math.sin(a) * r);
      }
      ctx.stroke();
      return;
    case "moon":
      ctx.arc(x, y, r, 0, Math.PI * 2);
      ctx.fill();
      ctx.globalCompositeOperation = "destination-out";
      ctx.beginPath();
      ctx.arc(x + r * 0.45, y - r * 0.2, r * 0.85, 0, Math.PI * 2);
      ctx.fill();
      ctx.globalCompositeOperation = "source-over";
      return;
    case "leaf":
      ctx.ellipse(x, y, r * 0.55, r, Math.PI / 4, 0, Math.PI * 2);
      break;
    case "paw":
      ctx.arc(x, y + r * 0.25, r * 0.5, 0, Math.PI * 2);
      for (const [dx, dy] of [[-0.6, -0.4], [-0.2, -0.75], [0.2, -0.75], [0.6, -0.4]]) {
        ctx.moveTo(x + dx * r + r * 0.2, y + dy * r);
        ctx.arc(x + dx * r, y + dy * r, r * 0.2, 0, Math.PI * 2);
      }
      break;
    case "book":
      ctx.rect(x - r, y - r * 0.7, r * 0.95, r * 1.4);
      ctx.rect(x + r * 0.05, y - r * 0.7, r * 0.95, r * 1.4);
      break;
    case "square":
      ctx.rect(x - r * 0.75, y - r * 0.75, r * 1.5, r * 1.5);
      break;
    default:
      ctx.arc(x, y, r * 0.8, 0, Math.PI * 2);
  }
  ctx.fill();
}

/** Atlas of made-up, kid-friendly shop signs (SIGN_COLS x SIGN_ROWS cells, 8:1 aspect). */
export function shopSignAtlas(scene: Scene): Texture {
  const W = 1024;
  const H = 1024;
  const cw = W / SIGN_COLS;
  const ch = H / SIGN_ROWS;
  return canvasTexture(scene, "shop-signs", [W, H], (ctx) => {
    ctx.clearRect(0, 0, W, H);
    SHOP_NAMES.forEach(([name, bg, ic], i) => {
      const x = (i % SIGN_COLS) * cw;
      const y = Math.floor(i / SIGN_COLS) * ch;
      ctx.fillStyle = "#1f2328";
      ctx.fillRect(x, y, cw, ch);
      ctx.fillStyle = bg;
      ctx.fillRect(x + 3, y + 3, cw - 6, ch - 6);
      const g = ctx.createLinearGradient(0, y, 0, y + ch);
      g.addColorStop(0, "rgba(255,255,255,0.25)");
      g.addColorStop(0.5, "rgba(255,255,255,0)");
      g.addColorStop(1, "rgba(0,0,0,0.2)");
      ctx.fillStyle = g;
      ctx.fillRect(x + 3, y + 3, cw - 6, ch - 6);
      icon(ctx, ic, x + 32, y + ch / 2, ch * 0.3);
      ctx.fillStyle = "#ffffff";
      ctx.textAlign = "center";
      ctx.textBaseline = "middle";
      let size = 40;
      ctx.font = `bold ${size}px "Segoe UI", Arial, sans-serif`;
      while (ctx.measureText(name).width > cw - 90 && size > 18) {
        size -= 2;
        ctx.font = `bold ${size}px "Segoe UI", Arial, sans-serif`;
      }
      ctx.lineWidth = 4;
      ctx.strokeStyle = "rgba(0,0,0,0.35)";
      ctx.strokeText(name, x + cw / 2 + 20, y + ch / 2 + 2);
      ctx.fillText(name, x + cw / 2 + 20, y + ch / 2 + 2);
    });
  });
}

export const BILLBOARD_COLS = 2;
export const BILLBOARD_ROWS = 4;
const ADS: { title: string; sub: string; bg: [string, string]; art: string }[] = [
  { title: "READ A BOOK TODAY!", sub: "Rescue City Library", bg: ["#3f7fd8", "#1f4fa0"], art: "book" },
  { title: "EAT YOUR VEGGIES!", sub: "Crunchy. Colourful. Yummy.", bg: ["#58c45a", "#2e8b3d"], art: "carrot" },
  { title: "MEET THE PANDAS!", sub: "Rescue City Zoo", bg: ["#ffd84a", "#f0a92a"], art: "panda" },
  { title: "RECYCLE!", sub: "Keep our city sparkling", bg: ["#2ec4b6", "#16867c"], art: "loop" },
  { title: "SUNNY BEACH", sub: "Summer fun for everyone", bg: ["#ffb04a", "#ff7a3c"], art: "sun" },
  { title: "BE KIND!", sub: "Smiles are free", bg: ["#ff8fb8", "#e0508a"], art: "heart" },
  { title: "ROCKET PIZZA", sub: "Out of this world!", bg: ["#7e57c2", "#4527a0"], art: "rocket" },
  { title: "WEAR YOUR HELMET", sub: "Safety first on bikes!", bg: ["#ff6b4a", "#d84315"], art: "helmet" },
];

/** Atlas of friendly billboard posters (BILLBOARD_COLS x BILLBOARD_ROWS cells, 2:1 aspect). */
export function billboardAtlas(scene: Scene): Texture {
  const W = 1024;
  const H = 1024;
  const cw = W / BILLBOARD_COLS;
  const ch = H / BILLBOARD_ROWS;
  return canvasTexture(scene, "billboards", [W, H], (ctx) => {
    ADS.forEach((ad, i) => {
      const x = (i % BILLBOARD_COLS) * cw;
      const y = Math.floor(i / BILLBOARD_COLS) * ch;
      const g = ctx.createLinearGradient(x, y, x + cw, y + ch);
      g.addColorStop(0, ad.bg[0]);
      g.addColorStop(1, ad.bg[1]);
      ctx.fillStyle = g;
      ctx.fillRect(x, y, cw, ch);
      ctx.fillStyle = "rgba(255,255,255,0.12)";
      for (let k = 0; k < 6; k++) {
        ctx.beginPath();
        ctx.arc(x + ((k * 97) % cw), y + ((k * 53) % ch), 20 + k * 6, 0, Math.PI * 2);
        ctx.fill();
      }
      const ax = x + cw * 0.8;
      const ay = y + ch * 0.5;
      const r = ch * 0.3;
      ctx.save();
      switch (ad.art) {
        case "book":
          ctx.fillStyle = "#ffffff";
          ctx.fillRect(ax - r, ay - r * 0.6, r * 0.95, r * 1.2);
          ctx.fillRect(ax + r * 0.05, ay - r * 0.6, r * 0.95, r * 1.2);
          ctx.fillStyle = "#c62828";
          ctx.fillRect(ax - 3, ay - r * 0.65, 6, r * 1.3);
          break;
        case "carrot":
          ctx.fillStyle = "#ff8c1a";
          ctx.beginPath();
          ctx.moveTo(ax - r * 0.3, ay - r * 0.5);
          ctx.lineTo(ax + r * 0.3, ay - r * 0.5);
          ctx.lineTo(ax, ay + r);
          ctx.fill();
          ctx.fillStyle = "#2e7d32";
          ctx.fillRect(ax - r * 0.2, ay - r * 0.9, r * 0.12, r * 0.4);
          ctx.fillRect(ax + r * 0.05, ay - r * 0.95, r * 0.12, r * 0.45);
          break;
        case "panda":
          ctx.fillStyle = "#222";
          for (const dx of [-0.6, 0.6]) {
            ctx.beginPath();
            ctx.arc(ax + dx * r, ay - r * 0.65, r * 0.3, 0, Math.PI * 2);
            ctx.fill();
          }
          ctx.fillStyle = "#fff";
          ctx.beginPath();
          ctx.arc(ax, ay, r * 0.8, 0, Math.PI * 2);
          ctx.fill();
          ctx.fillStyle = "#222";
          for (const dx of [-0.32, 0.32]) {
            ctx.beginPath();
            ctx.ellipse(ax + dx * r, ay - r * 0.1, r * 0.17, r * 0.24, dx * 1.5, 0, Math.PI * 2);
            ctx.fill();
          }
          ctx.beginPath();
          ctx.arc(ax, ay + r * 0.25, r * 0.1, 0, Math.PI * 2);
          ctx.fill();
          break;
        case "loop":
          ctx.strokeStyle = "#ffffff";
          ctx.lineWidth = r * 0.22;
          ctx.beginPath();
          ctx.arc(ax, ay, r * 0.7, 0.3, Math.PI * 1.7);
          ctx.stroke();
          ctx.fillStyle = "#ffffff";
          ctx.beginPath();
          ctx.moveTo(ax + r * 0.75, ay - r * 0.55);
          ctx.lineTo(ax + r * 0.95, ay + r * 0.05);
          ctx.lineTo(ax + r * 0.35, ay - r * 0.05);
          ctx.fill();
          break;
        case "sun":
          ctx.fillStyle = "#fff6b0";
          ctx.beginPath();
          ctx.arc(ax, ay, r * 0.55, 0, Math.PI * 2);
          ctx.fill();
          ctx.strokeStyle = "#fff6b0";
          ctx.lineWidth = 6;
          for (let k = 0; k < 10; k++) {
            const a = (k / 10) * Math.PI * 2;
            ctx.beginPath();
            ctx.moveTo(ax + Math.cos(a) * r * 0.7, ay + Math.sin(a) * r * 0.7);
            ctx.lineTo(ax + Math.cos(a) * r, ay + Math.sin(a) * r);
            ctx.stroke();
          }
          break;
        case "heart":
          ctx.fillStyle = "#ffffff";
          ctx.beginPath();
          ctx.moveTo(ax, ay + r * 0.8);
          ctx.bezierCurveTo(ax - r * 1.2, ay - r * 0.1, ax - r * 0.5, ay - r * 0.9, ax, ay - r * 0.35);
          ctx.bezierCurveTo(ax + r * 0.5, ay - r * 0.9, ax + r * 1.2, ay - r * 0.1, ax, ay + r * 0.8);
          ctx.fill();
          break;
        case "rocket":
          ctx.translate(ax, ay);
          ctx.rotate(-0.6);
          ctx.fillStyle = "#ffffff";
          ctx.beginPath();
          ctx.ellipse(0, 0, r * 0.3, r * 0.8, 0, 0, Math.PI * 2);
          ctx.fill();
          ctx.fillStyle = "#ffcc33";
          ctx.beginPath();
          ctx.moveTo(-r * 0.2, r * 0.75);
          ctx.lineTo(r * 0.2, r * 0.75);
          ctx.lineTo(0, r * 1.2);
          ctx.fill();
          ctx.fillStyle = "#4fc3f7";
          ctx.beginPath();
          ctx.arc(0, -r * 0.2, r * 0.13, 0, Math.PI * 2);
          ctx.fill();
          break;
        case "helmet":
          ctx.fillStyle = "#ffffff";
          ctx.beginPath();
          ctx.arc(ax, ay + r * 0.2, r * 0.8, Math.PI, 0);
          ctx.fill();
          ctx.fillStyle = "#ffd54f";
          ctx.fillRect(ax - r * 0.85, ay + r * 0.15, r * 1.7, r * 0.15);
          break;
      }
      ctx.restore();
      ctx.textAlign = "left";
      ctx.textBaseline = "middle";
      ctx.fillStyle = "#ffffff";
      let size = 52;
      ctx.font = `900 ${size}px "Segoe UI", Arial, sans-serif`;
      while (ctx.measureText(ad.title).width > cw * 0.62 && size > 22) {
        size -= 2;
        ctx.font = `900 ${size}px "Segoe UI", Arial, sans-serif`;
      }
      ctx.lineWidth = 6;
      ctx.strokeStyle = "rgba(0,0,0,0.25)";
      ctx.strokeText(ad.title, x + 24, y + ch * 0.42);
      ctx.fillText(ad.title, x + 24, y + ch * 0.42);
      ctx.font = `600 24px "Segoe UI", Arial, sans-serif`;
      ctx.fillText(ad.sub, x + 26, y + ch * 0.68);
      ctx.strokeStyle = "#ffffff";
      ctx.lineWidth = 8;
      ctx.strokeRect(x + 4, y + 4, cw - 8, ch - 8);
    });
  });
}
