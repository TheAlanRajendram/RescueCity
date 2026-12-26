import { DynamicTexture, Texture, type Scene } from "@babylonjs/core";
import { Rng } from "../core/rng";
import { CELL, CITY_MAX, CITY_MIN, GRID, ROAD_W, roadPos } from "./cityGen";

export type FacadeKind = "tower" | "office" | "shop" | "house" | "warehouse" | "station";

/** Size in meters that one texture tile covers (width, height). */
export const FACADE_TILE: Record<FacadeKind, [number, number]> = {
  tower: [8, 7],
  office: [8, 7],
  shop: [8, 6.4],
  house: [7, 6],
  warehouse: [12, 12],
  station: [8, 7],
};

export function canvasTexture(
  scene: Scene,
  name: string,
  size: number | [number, number],
  draw: (ctx: CanvasRenderingContext2D, s: number, h: number) => void,
  mipmaps = true,
) {
  const [w, h] = typeof size === "number" ? [size, size] : size;
  const tex = new DynamicTexture(name, { width: w, height: h }, scene, mipmaps, Texture.TRILINEAR_SAMPLINGMODE);
  const ctx = tex.getContext() as unknown as CanvasRenderingContext2D;
  draw(ctx, w, h);
  tex.update(true);
  tex.wrapU = Texture.WRAP_ADDRESSMODE;
  tex.wrapV = Texture.WRAP_ADDRESSMODE;
  tex.anisotropicFilteringLevel = 8;
  return tex;
}

export function makeCanvas(w: number, h = w): CanvasRenderingContext2D {
  const c = document.createElement("canvas");
  c.width = w;
  c.height = h;
  return c.getContext("2d", { willReadFrequently: true })!;
}

/** Converts a grayscale height canvas into a tangent-space normal map texture (tileable). */
export function normalTexture(scene: Scene, name: string, height: CanvasRenderingContext2D, strength: number): Texture {
  const w = height.canvas.width;
  const h = height.canvas.height;
  const src = height.getImageData(0, 0, w, h).data;
  return canvasTexture(scene, name, [w, h], (ctx) => {
    const out = ctx.createImageData(w, h);
    const H = (x: number, y: number) => src[((((y + h) % h) * w + ((x + w) % w)) * 4)] / 255;
    for (let y = 0; y < h; y++) {
      for (let x = 0; x < w; x++) {
        const dx = (H(x + 1, y) - H(x - 1, y)) * strength;
        const dy = (H(x, y + 1) - H(x, y - 1)) * strength;
        const l = Math.hypot(dx, dy, 1);
        const i = (y * w + x) * 4;
        out.data[i] = ((-dx / l) * 0.5 + 0.5) * 255;
        out.data[i + 1] = ((dy / l) * 0.5 + 0.5) * 255;
        out.data[i + 2] = ((1 / l) * 0.5 + 0.5) * 255;
        out.data[i + 3] = 255;
      }
    }
    ctx.putImageData(out, 0, 0);
  });
}

export function noise(ctx: CanvasRenderingContext2D, s: number, rng: Rng, alpha: number, count: number, size = 2, h = s) {
  for (let i = 0; i < count; i++) {
    const v = rng.int(0, 255);
    ctx.fillStyle = `rgba(${v},${v},${v},${alpha})`;
    ctx.fillRect(rng.int(0, s), rng.int(0, h), size, size);
  }
}

/** Soft multiplicative blotches (values <= 1) used as large-scale variation via ambientTexture. */
function blotches(ctx: CanvasRenderingContext2D, s: number, rng: Rng, count: number, rMin: number, rMax: number, colors: string[]) {
  for (let i = 0; i < count; i++) {
    const x = rng.range(0, s);
    const y = rng.range(0, s);
    const r = rng.range(rMin, rMax);
    const col = rng.pick(colors);
    // Draw wrapped copies so the texture tiles seamlessly.
    for (const ox of [-s, 0, s]) {
      for (const oy of [-s, 0, s]) {
        if (x + ox + r < 0 || x + ox - r > s || y + oy + r < 0 || y + oy - r > s) continue;
        const g = ctx.createRadialGradient(x + ox, y + oy, 0, x + ox, y + oy, r);
        g.addColorStop(0, col);
        g.addColorStop(1, col.replace(/[\d.]+\)$/, "0)"));
        ctx.fillStyle = g;
        ctx.fillRect(x + ox - r, y + oy - r, r * 2, r * 2);
      }
    }
  }
}

export function asphaltTexture(scene: Scene): Texture {
  const rng = new Rng(11);
  return canvasTexture(scene, "asphalt", 512, (ctx, s) => {
    ctx.fillStyle = "#5a5e66";
    ctx.fillRect(0, 0, s, s);
    noise(ctx, s, rng, 0.1, 26000, 2);
    for (let i = 0; i < 5000; i++) {
      const v = rng.int(150, 210);
      ctx.fillStyle = `rgba(${v},${v},${v + 6},0.16)`;
      ctx.fillRect(rng.int(0, s), rng.int(0, s), 1, 1);
    }
    blotches(ctx, s, rng, 14, 20, 70, ["rgba(20,22,28,0.10)", "rgba(120,120,125,0.06)"]);
  });
}

export function grassTexture(scene: Scene): Texture {
  const rng = new Rng(21);
  return canvasTexture(scene, "grass", 512, (ctx, s) => {
    ctx.fillStyle = "#5c9a3a";
    ctx.fillRect(0, 0, s, s);
    blotches(ctx, s, rng, 20, 30, 90, ["rgba(70,120,40,0.35)", "rgba(130,170,60,0.25)"]);
    for (let i = 0; i < 30000; i++) {
      const g = rng.int(110, 200);
      ctx.fillStyle = `rgba(${rng.int(50, 120)},${g},${rng.int(30, 70)},0.35)`;
      ctx.fillRect(rng.int(0, s), rng.int(0, s), 2, rng.int(2, 6));
    }
    for (let i = 0; i < 160; i++) {
      ctx.fillStyle = rng.pick(["rgba(255,255,255,0.7)", "rgba(255,230,90,0.75)", "rgba(240,180,220,0.6)"]);
      ctx.beginPath();
      ctx.arc(rng.int(0, s), rng.int(0, s), rng.range(1, 2.2), 0, Math.PI * 2);
      ctx.fill();
    }
  });
}

/** Large-scale multiplicative variation for grass/lawns (use as ambientTexture with low tiling). */
export function groundMacroTexture(scene: Scene): Texture {
  const rng = new Rng(23);
  return canvasTexture(scene, "ground-macro", 256, (ctx, s) => {
    ctx.fillStyle = "#ffffff";
    ctx.fillRect(0, 0, s, s);
    blotches(ctx, s, rng, 40, 18, 60, ["rgba(150,185,140,0.35)", "rgba(255,240,170,0.35)", "rgba(170,200,150,0.3)"]);
    blotches(ctx, s, rng, 60, 4, 14, ["rgba(140,170,120,0.25)", "rgba(255,245,200,0.25)"]);
  });
}

export function concreteTexture(scene: Scene): Texture {
  const rng = new Rng(31);
  return canvasTexture(scene, "concrete", 256, (ctx, s) => {
    ctx.fillStyle = "#bdbbb6";
    ctx.fillRect(0, 0, s, s);
    noise(ctx, s, rng, 0.08, 6000, 2);
    ctx.strokeStyle = "rgba(60,60,60,0.35)";
    ctx.lineWidth = 2;
    for (let i = 0; i <= s; i += s / 2) {
      ctx.beginPath();
      ctx.moveTo(i, 0);
      ctx.lineTo(i, s);
      ctx.moveTo(0, i);
      ctx.lineTo(s, i);
      ctx.stroke();
    }
  });
}

/** Sidewalk pavers (one texture tile = 4 m): albedo + height for a normal map. */
export function paverTextures(scene: Scene): { albedo: Texture; normal: Texture } {
  const rng = new Rng(33);
  const S = 512;
  const n = 8;
  const cell = S / n;
  const h = makeCanvas(S);
  h.fillStyle = "#000";
  h.fillRect(0, 0, S, S);
  const albedo = canvasTexture(scene, "pavers", S, (ctx) => {
    ctx.fillStyle = "#8f8d88";
    ctx.fillRect(0, 0, S, S);
    for (let j = 0; j < n; j++) {
      for (let i = 0; i < n; i++) {
        const v = rng.int(178, 206);
        const warm = rng.int(-4, 6);
        ctx.fillStyle = `rgb(${v + warm},${v + warm * 0.6},${v - warm})`;
        ctx.fillRect(i * cell + 2, j * cell + 2, cell - 4, cell - 4);
        h.fillStyle = "#c8c8c8";
        h.fillRect(i * cell + 2, j * cell + 2, cell - 4, cell - 4);
        h.fillStyle = "#ffffff";
        h.fillRect(i * cell + 4, j * cell + 4, cell - 8, cell - 8);
      }
    }
    noise(ctx, S, rng, 0.07, 14000, 2);
    blotches(ctx, S, rng, 10, 15, 50, ["rgba(90,85,80,0.08)"]);
  });
  return { albedo, normal: normalTexture(scene, "pavers-normal", h, 2.2) };
}

export function roofTexture(scene: Scene): Texture {
  const rng = new Rng(41);
  return canvasTexture(scene, "roof", 256, (ctx, s) => {
    ctx.fillStyle = "#d9d6d0";
    ctx.fillRect(0, 0, s, s);
    for (let y = 0; y < s; y += 16) {
      const g = ctx.createLinearGradient(0, y, 0, y + 16);
      g.addColorStop(0, "rgba(255,255,255,0.12)");
      g.addColorStop(0.75, "rgba(0,0,0,0.0)");
      g.addColorStop(1, "rgba(0,0,0,0.28)");
      ctx.fillStyle = g;
      ctx.fillRect(0, y, s, 16);
      ctx.fillStyle = "rgba(0,0,0,0.18)";
      for (let x = (y / 16) % 2 ? 0 : 8; x < s; x += 16) ctx.fillRect(x, y, 2, 16);
    }
    noise(ctx, s, rng, 0.06, 3000, 2);
  });
}

/** Flat roof membrane with gravel speckle and seams. */
export function flatRoofTexture(scene: Scene): Texture {
  const rng = new Rng(43);
  return canvasTexture(scene, "flat-roof", 256, (ctx, s) => {
    ctx.fillStyle = "#a9a7a2";
    ctx.fillRect(0, 0, s, s);
    noise(ctx, s, rng, 0.14, 9000, 2);
    ctx.fillStyle = "rgba(0,0,0,0.12)";
    for (let i = 0; i < s; i += 64) ctx.fillRect(i, 0, 2, s);
    blotches(ctx, s, rng, 8, 20, 60, ["rgba(60,60,60,0.12)", "rgba(255,255,255,0.1)"]);
  });
}

export function containerTexture(scene: Scene): Texture {
  return canvasTexture(scene, "container", 256, (ctx, s) => {
    ctx.fillStyle = "#e8e8e8";
    ctx.fillRect(0, 0, s, s);
    for (let x = 0; x < s; x += 10) {
      const g = ctx.createLinearGradient(x, 0, x + 10, 0);
      g.addColorStop(0, "rgba(255,255,255,0.12)");
      g.addColorStop(0.5, "rgba(0,0,0,0.2)");
      g.addColorStop(1, "rgba(255,255,255,0.12)");
      ctx.fillStyle = g;
      ctx.fillRect(x, 0, 10, s);
    }
    ctx.strokeStyle = "rgba(0,0,0,0.4)";
    ctx.lineWidth = 6;
    ctx.strokeRect(3, 3, s - 6, s - 6);
    ctx.fillStyle = "rgba(0,0,0,0.25)";
    ctx.fillRect(s * 0.86, s * 0.15, 4, s * 0.7);
  });
}

/** Tileable water normal map built from summed sine waves. */
export function waterNormalTexture(scene: Scene): Texture {
  const rng = new Rng(51);
  const S = 256;
  const h = makeCanvas(S);
  const img = h.createImageData(S, S);
  const waves = Array.from({ length: 14 }, () => ({
    kx: rng.int(-6, 6) || 1,
    ky: rng.int(-6, 6),
    a: rng.range(0.3, 1),
    p: rng.range(0, Math.PI * 2),
  }));
  for (let y = 0; y < S; y++) {
    for (let x = 0; x < S; x++) {
      let v = 0;
      for (const w of waves) v += w.a * Math.sin(((w.kx * x + w.ky * y) / S) * Math.PI * 2 + w.p);
      const c = 128 + v * 14;
      const i = (y * S + x) * 4;
      img.data[i] = img.data[i + 1] = img.data[i + 2] = c;
      img.data[i + 3] = 255;
    }
  }
  h.putImageData(img, 0, 0);
  return normalTexture(scene, "water-bump", h, 3);
}

/**
 * Whole-city road overlay (ambientTexture, multiplicative): darker tyre tracks in lanes, gutters along
 * curbs, repaired patches and cracks. Maps 1:1 onto the city-sized road ground.
 */
export function roadMacroTexture(scene: Scene, size = 2048): Texture {
  const rng = new Rng(71);
  const span = CITY_MAX - CITY_MIN;
  const P = (v: number) => ((v - CITY_MIN) / span) * size;
  const Pz = (z: number) => ((CITY_MAX - z) / span) * size;
  const k = size / span;
  const tex = canvasTexture(scene, "road-macro", size, (ctx, s) => {
    ctx.fillStyle = "#ffffff";
    ctx.fillRect(0, 0, s, s);
    for (let a = 0; a <= GRID; a++) {
      const c = roadPos(a);
      for (const lane of [-3.4, 3.4]) {
        for (const off of [-0.9, 0.9]) {
          ctx.fillStyle = "rgba(70,70,80,0.16)";
          ctx.fillRect(P(c + lane + off) - 0.5 * k, 0, 0.9 * k, s);
          ctx.fillRect(0, Pz(c + lane + off) - 0.5 * k, s, 0.9 * k);
        }
      }
      for (const edge of [-ROAD_W / 2, ROAD_W / 2 - 1]) {
        ctx.fillStyle = "rgba(80,75,70,0.22)";
        ctx.fillRect(P(c + edge), 0, 1 * k, s);
        ctx.fillRect(0, Pz(c + edge + 1), s, 1 * k);
      }
    }
    // Patches and cracks along the roads.
    for (let i = 0; i < 260; i++) {
      const along = rng.range(CITY_MIN, CITY_MAX);
      const line = roadPos(rng.int(0, GRID)) + rng.range(-5, 5);
      const vertical = rng.chance(0.5);
      const w = rng.range(1.5, 5) * k;
      const hh = rng.range(1.5, 7) * k;
      const x = vertical ? P(line) : P(along);
      const y = vertical ? Pz(along) : Pz(line);
      ctx.fillStyle = rng.chance(0.5) ? "rgba(60,62,70,0.18)" : "rgba(255,255,255,0)";
      ctx.fillRect(x - w / 2, y - hh / 2, w, hh);
      ctx.strokeStyle = "rgba(40,40,45,0.35)";
      ctx.lineWidth = 1;
      ctx.beginPath();
      let cx = x;
      let cy = y;
      ctx.moveTo(cx, cy);
      for (let j = 0; j < 5; j++) {
        cx += rng.range(-3, 3) * k * (vertical ? 0.4 : 1);
        cy += rng.range(-3, 3) * k * (vertical ? 1 : 0.4);
        ctx.lineTo(cx, cy);
      }
      ctx.stroke();
    }
    // Darker, oil-stained intersection boxes.
    for (let i = 0; i <= GRID; i++) {
      for (let j = 0; j <= GRID; j++) {
        const x = P(roadPos(i));
        const y = Pz(roadPos(j));
        const r = (ROAD_W / 2) * k;
        const g = ctx.createRadialGradient(x, y, 0, x, y, r * 1.6);
        g.addColorStop(0, "rgba(60,60,70,0.16)");
        g.addColorStop(1, "rgba(60,60,70,0)");
        ctx.fillStyle = g;
        ctx.fillRect(x - r * 1.6, y - r * 1.6, r * 3.2, r * 3.2);
      }
    }
    void CELL;
  });
  tex.wrapU = Texture.CLAMP_ADDRESSMODE;
  tex.wrapV = Texture.CLAMP_ADDRESSMODE;
  return tex;
}

/** Warm radial light pool projected below street lamps at night. */
export function lightPoolTexture(scene: Scene): Texture {
  const tex = canvasTexture(scene, "light-pool", 128, (ctx, s) => {
    ctx.clearRect(0, 0, s, s);
    const g = ctx.createRadialGradient(s / 2, s / 2, 0, s / 2, s / 2, s / 2);
    g.addColorStop(0, "rgba(255,214,150,1)");
    g.addColorStop(0.35, "rgba(255,190,120,0.55)");
    g.addColorStop(0.7, "rgba(255,170,100,0.15)");
    g.addColorStop(1, "rgba(255,160,90,0)");
    ctx.fillStyle = g;
    ctx.fillRect(0, 0, s, s);
  });
  tex.hasAlpha = true;
  tex.wrapU = Texture.CLAMP_ADDRESSMODE;
  tex.wrapV = Texture.CLAMP_ADDRESSMODE;
  return tex;
}

/** Manhole cover / drain grate atlas: left half manhole, right half grate. */
export function streetMetalTexture(scene: Scene): Texture {
  const tex = canvasTexture(scene, "street-metal", [256, 128], (ctx) => {
    ctx.clearRect(0, 0, 256, 128);
    ctx.fillStyle = "#3a3c40";
    ctx.beginPath();
    ctx.arc(64, 64, 62, 0, Math.PI * 2);
    ctx.fill();
    ctx.strokeStyle = "#6d7076";
    ctx.lineWidth = 5;
    ctx.beginPath();
    ctx.arc(64, 64, 58, 0, Math.PI * 2);
    ctx.stroke();
    ctx.lineWidth = 3;
    for (let i = -48; i <= 48; i += 12) {
      ctx.beginPath();
      const w = Math.sqrt(52 * 52 - i * i);
      ctx.moveTo(64 - w, 64 + i);
      ctx.lineTo(64 + w, 64 + i);
      ctx.stroke();
    }
    ctx.fillStyle = "#2b2d30";
    ctx.fillRect(132, 8, 120, 112);
    ctx.fillStyle = "#5e6167";
    for (let x = 140; x < 248; x += 12) ctx.fillRect(x, 14, 6, 100);
  });
  tex.hasAlpha = true;
  tex.wrapU = Texture.CLAMP_ADDRESSMODE;
  tex.wrapV = Texture.CLAMP_ADDRESSMODE;
  return tex;
}

/** Awning stripe atlas: 4 rows (red, green, blue, orange) of coloured/white stripes. */
export const AWNING_ROWS = 4;
export function awningTexture(scene: Scene): Texture {
  const colors = ["#d9433a", "#2f9e5a", "#2c6fb8", "#ee9a2a"];
  return canvasTexture(scene, "awning", [128, 256], (ctx, w) => {
    for (let r = 0; r < AWNING_ROWS; r++) {
      const y = r * 64;
      for (let x = 0; x < w; x += 32) {
        ctx.fillStyle = colors[r];
        ctx.fillRect(x, y, 16, 64);
        ctx.fillStyle = "#f7f4ec";
        ctx.fillRect(x + 16, y, 16, 64);
      }
      const g = ctx.createLinearGradient(0, y, 0, y + 64);
      g.addColorStop(0, "rgba(255,255,255,0.1)");
      g.addColorStop(1, "rgba(0,0,0,0.18)");
      ctx.fillStyle = g;
      ctx.fillRect(0, y, w, 64);
    }
  });
}
/** Soft round sprite for particles. */
export function softDotTexture(scene: Scene, name = "soft-dot", inner = "rgba(255,255,255,1)", outer = "rgba(255,255,255,0)"): Texture {
  const tex = canvasTexture(
    scene,
    name,
    64,
    (ctx, s) => {
      ctx.clearRect(0, 0, s, s);
      const g = ctx.createRadialGradient(s / 2, s / 2, 0, s / 2, s / 2, s / 2);
      g.addColorStop(0, inner);
      g.addColorStop(0.4, inner.replace(/[\d.]+\)$/, "0.6)"));
      g.addColorStop(1, outer);
      ctx.fillStyle = g;
      ctx.fillRect(0, 0, s, s);
    },
    true,
  );
  tex.hasAlpha = true;
  tex.wrapU = Texture.CLAMP_ADDRESSMODE;
  tex.wrapV = Texture.CLAMP_ADDRESSMODE;
  return tex;
}

export function smokeTexture(scene: Scene): Texture {
  const rng = new Rng(61);
  const tex = canvasTexture(scene, "smoke", 128, (ctx, s) => {
    ctx.clearRect(0, 0, s, s);
    for (let i = 0; i < 14; i++) {
      const x = s / 2 + rng.range(-20, 20);
      const y = s / 2 + rng.range(-20, 20);
      const r = rng.range(20, 40);
      const g = ctx.createRadialGradient(x, y, 0, x, y, r);
      g.addColorStop(0, "rgba(255,255,255,0.35)");
      g.addColorStop(1, "rgba(255,255,255,0)");
      ctx.fillStyle = g;
      ctx.fillRect(0, 0, s, s);
    }
  });
  tex.hasAlpha = true;
  tex.wrapU = Texture.CLAMP_ADDRESSMODE;
  tex.wrapV = Texture.CLAMP_ADDRESSMODE;
  return tex;
}

export type LiveryKind = "police" | "fire" | "ambulance" | "police-gold" | "fire-gold" | "ambulance-gold";

/** Side decal texture for emergency vehicles. */
export function liveryTexture(scene: Scene, kind: LiveryKind): Texture {
  const gold = kind.endsWith("gold");
  const base = kind.replace("-gold", "") as "police" | "fire" | "ambulance";
  const tex = canvasTexture(scene, `livery-${kind}`, 512, (ctx, s) => {
    ctx.clearRect(0, 0, s, s);
    const h = s / 4;
    if (base === "police") {
      ctx.fillStyle = gold ? "#e8b923" : "#1f4fd1";
      ctx.fillRect(0, h * 1.2, s, h * 1.1);
      ctx.fillStyle = "#ffffff";
      ctx.fillRect(0, h * 1.2 + 6, s, 6);
    } else if (base === "ambulance") {
      const sq = h * 0.55;
      for (let x = 0; x < s; x += sq) {
        ctx.fillStyle = (x / sq) % 2 < 1 ? "#18a85c" : gold ? "#e8b923" : "#ffd400";
        ctx.fillRect(x, h * 1.3, sq, sq);
        ctx.fillStyle = (x / sq) % 2 < 1 ? (gold ? "#e8b923" : "#ffd400") : "#18a85c";
        ctx.fillRect(x, h * 1.3 + sq, sq, sq);
      }
    } else {
      ctx.fillStyle = gold ? "#e8b923" : "#f6f6f6";
      ctx.fillRect(0, h * 1.6, s, h * 0.35);
      ctx.fillStyle = "#ffd400";
      ctx.fillRect(0, h * 1.6 + h * 0.35, s, 8);
    }
    const label = base === "police" ? "POLICE" : base === "fire" ? "FIRE RESCUE" : "AMBULANCE";
    ctx.font = `bold ${Math.floor(h * 0.62)}px "Segoe UI", Arial, sans-serif`;
    ctx.textAlign = "center";
    ctx.textBaseline = "middle";
    ctx.lineWidth = 8;
    ctx.strokeStyle = base === "police" ? "#0b1d4d" : base === "fire" ? "#7a0d00" : "#0d4d2b";
    ctx.fillStyle = "#ffffff";
    const y = base === "fire" ? h * 1.05 : h * 0.7;
    ctx.strokeText(label, s / 2, y);
    ctx.fillText(label, s / 2, y);
    ctx.font = `bold ${Math.floor(h * 0.3)}px "Segoe UI", Arial, sans-serif`;
    ctx.fillStyle = base === "police" ? "#1f4fd1" : base === "fire" ? "#ffffff" : "#0d4d2b";
    ctx.fillText("RESCUE CITY  •  CALL 112", s / 2, h * 3.1);
  });
  tex.hasAlpha = true;
  return tex;
}

/** Text sign texture (used for station signs). */
export function signTexture(scene: Scene, text: string, bg: string, fg = "#ffffff"): Texture {
  const tex = new DynamicTexture(`sign-${text}`, { width: 1024, height: 192 }, scene, true);
  const ctx = tex.getContext() as unknown as CanvasRenderingContext2D;
  ctx.fillStyle = bg;
  ctx.fillRect(0, 0, 1024, 192);
  ctx.fillStyle = fg;
  ctx.font = 'bold 120px "Segoe UI", Arial, sans-serif';
  ctx.textAlign = "center";
  ctx.textBaseline = "middle";
  ctx.fillText(text, 512, 100);
  tex.update(true);
  return tex;
}
