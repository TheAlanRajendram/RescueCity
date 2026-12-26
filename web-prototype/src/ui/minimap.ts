import { CITY_MAX, CITY_MIN, GRID, ROAD_W, WATER_Z, WORLD_MAX_X, WORLD_MAX_Z, WORLD_MIN_X, roadPos, type City } from "../world/cityGen";
import type { Marker } from "../gameplay/markers";
import type { Vec2 } from "../core/math";
import { ROLE_INFO } from "../core/types";

const SCALE = 1;
const MIN_X = WORLD_MIN_X;
const MAX_Z = WORLD_MAX_Z;
const W = Math.ceil((WORLD_MAX_X - WORLD_MIN_X) * SCALE);
const H = Math.ceil((WORLD_MAX_Z - (WATER_Z - 120)) * SCALE);

export const toMap = (x: number, z: number) => ({ x: (x - MIN_X) * SCALE, y: (MAX_Z - z) * SCALE });
export const fromMap = (mx: number, my: number) => ({ x: mx / SCALE + MIN_X, z: MAX_Z - my / SCALE });

/** Pre-renders the city into an offscreen canvas used by the minimap and the big map. */
export function renderCityMap(city: City): HTMLCanvasElement {
  const c = document.createElement("canvas");
  c.width = W;
  c.height = H;
  const ctx = c.getContext("2d")!;
  ctx.fillStyle = "#5f8f4a";
  ctx.fillRect(0, 0, W, H);
  // Water
  const wy = toMap(0, WATER_Z).y;
  ctx.fillStyle = "#2c6e9a";
  ctx.fillRect(0, wy, W, H - wy);
  // Quay
  const q0 = toMap(MIN_X, CITY_MIN);
  ctx.fillStyle = "#a9a7a0";
  ctx.fillRect(0, q0.y, W, wy - q0.y);
  // Roads
  const a = toMap(CITY_MIN, CITY_MAX);
  ctx.fillStyle = "#3b4150";
  ctx.fillRect(a.x, a.y, (CITY_MAX - CITY_MIN) * SCALE, (CITY_MAX - CITY_MIN) * SCALE);
  // Blocks
  for (const b of city.blocks) {
    const p = toMap(b.x0, b.z1);
    const w = (b.x1 - b.x0) * SCALE;
    ctx.fillStyle = "#c9c6bf";
    ctx.fillRect(p.x, p.y, w, w);
    const inner =
      b.district === "park" || b.district === "suburbs" || b.special
        ? "#76b257"
        : b.district === "industrial" || b.district === "harbor"
          ? "#9b9a96"
          : "#d8d4cc";
    ctx.fillStyle = inner;
    ctx.fillRect(p.x + 3 * SCALE, p.y + 3 * SCALE, w - 6 * SCALE, w - 6 * SCALE);
    if (b.pond) {
      const pp = toMap(b.pond.x, b.pond.z);
      ctx.fillStyle = "#3f86b5";
      ctx.beginPath();
      ctx.arc(pp.x, pp.y, b.pond.r * SCALE, 0, Math.PI * 2);
      ctx.fill();
    }
  }
  // Buildings
  for (const bd of city.buildings) {
    const p = toMap(bd.x - bd.w / 2, bd.z + bd.d / 2);
    const station = bd.kind === "police" ? ROLE_INFO.police.color : bd.kind === "fire" ? ROLE_INFO.fire.color : bd.kind === "hospital" ? ROLE_INFO.medic.color : null;
    ctx.fillStyle = station ?? (bd.kind === "house" ? "#e3b98f" : bd.kind === "tower" ? "#8ea3bd" : "#b3aea4");
    ctx.fillRect(p.x, p.y, bd.w * SCALE, bd.d * SCALE);
  }
  // Trees
  ctx.fillStyle = "#3d7a33";
  for (const t of city.trees) {
    const p = toMap(t.x, t.z);
    ctx.beginPath();
    ctx.arc(p.x, p.y, 2.2 * t.s * SCALE, 0, Math.PI * 2);
    ctx.fill();
  }
  // Center lines
  ctx.strokeStyle = "rgba(255,210,80,0.35)";
  ctx.lineWidth = 1;
  for (let i = 0; i <= GRID; i++) {
    const p1 = toMap(roadPos(i), CITY_MIN + ROAD_W);
    const p2 = toMap(roadPos(i), CITY_MAX - ROAD_W);
    ctx.beginPath();
    ctx.moveTo(p1.x, p1.y);
    ctx.lineTo(p2.x, p2.y);
    ctx.stroke();
    const p3 = toMap(CITY_MIN + ROAD_W, roadPos(i));
    const p4 = toMap(CITY_MAX - ROAD_W, roadPos(i));
    ctx.beginPath();
    ctx.moveTo(p3.x, p3.y);
    ctx.lineTo(p4.x, p4.y);
    ctx.stroke();
  }
  return c;
}

export interface MapState {
  x: number;
  z: number;
  heading: number;
  camYaw: number;
  markers: Marker[];
  route: Vec2[] | null;
  waypoint: Vec2 | null;
}

function drawIcon(ctx: CanvasRenderingContext2D, x: number, y: number, color: string, label: string, r = 9) {
  ctx.fillStyle = color;
  ctx.strokeStyle = "#fff";
  ctx.lineWidth = 2;
  ctx.beginPath();
  ctx.arc(x, y, r, 0, Math.PI * 2);
  ctx.fill();
  ctx.stroke();
  if (label) {
    ctx.fillStyle = "#fff";
    ctx.font = `bold ${Math.round(r * 1.2)}px Segoe UI, sans-serif`;
    ctx.textAlign = "center";
    ctx.textBaseline = "middle";
    ctx.fillText(label, x, y + 1);
  }
}

function drawPlayer(ctx: CanvasRenderingContext2D, x: number, y: number, rot: number, size: number) {
  ctx.save();
  ctx.translate(x, y);
  ctx.rotate(rot);
  ctx.fillStyle = "#ffffff";
  ctx.strokeStyle = "#1b4dff";
  ctx.lineWidth = 3;
  ctx.beginPath();
  ctx.moveTo(0, -size);
  ctx.lineTo(size * 0.75, size);
  ctx.lineTo(0, size * 0.5);
  ctx.lineTo(-size * 0.75, size);
  ctx.closePath();
  ctx.stroke();
  ctx.fill();
  ctx.restore();
}

/** Draws the rotating circular minimap. */
export class Minimap {
  private ctx: CanvasRenderingContext2D;
  zoom = 1.6;

  constructor(
    private canvas: HTMLCanvasElement,
    private cityMap: HTMLCanvasElement,
    private city: City,
  ) {
    this.ctx = canvas.getContext("2d")!;
  }

  draw(s: MapState) {
    const ctx = this.ctx;
    const size = this.canvas.width;
    const half = size / 2;
    const p = toMap(s.x, s.z);
    ctx.clearRect(0, 0, size, size);
    ctx.save();
    ctx.translate(half, half);
    ctx.rotate(-s.camYaw);
    ctx.scale(this.zoom, this.zoom);
    ctx.translate(-p.x, -p.y);
    ctx.drawImage(this.cityMap, 0, 0);
    if (s.route && s.route.length > 1) {
      ctx.strokeStyle = "#b14dff";
      ctx.lineWidth = 6 / this.zoom + 2;
      ctx.lineJoin = "round";
      ctx.lineCap = "round";
      ctx.beginPath();
      s.route.forEach((pt, i) => {
        const m = toMap(pt.x, pt.z);
        if (i === 0) ctx.moveTo(m.x, m.y);
        else ctx.lineTo(m.x, m.y);
      });
      ctx.stroke();
    }
    for (const mk of s.markers) {
      if (mk.opts.area) {
        const m = toMap(mk.x, mk.z);
        ctx.fillStyle = mk.color + "44";
        ctx.strokeStyle = mk.color;
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.arc(m.x, m.y, (mk.opts.radius ?? 30) * SCALE, 0, Math.PI * 2);
        ctx.fill();
        ctx.stroke();
      }
    }
    ctx.restore();

    // Stations (always visible, clamped to edge).
    const items: { x: number; z: number; color: string; label: string; r?: number }[] = this.city.stations.map((st) => ({
      x: st.entrance.x,
      z: st.entrance.z,
      color: ROLE_INFO[st.role].color,
      label: st.role === "police" ? "P" : st.role === "fire" ? "F" : "H",
      r: 8,
    }));
    if (s.waypoint) items.push({ x: s.waypoint.x, z: s.waypoint.z, color: "#b14dff", label: "★" });
    for (const mk of s.markers) if (!mk.opts.area) items.push({ x: mk.x, z: mk.z, color: mk.color, label: mk.opts.icon ?? "!", r: 10 });
    const maxR = half - 14;
    for (const it of items) {
      const m = toMap(it.x, it.z);
      let dx = (m.x - p.x) * this.zoom;
      let dy = (m.y - p.y) * this.zoom;
      const c = Math.cos(-s.camYaw);
      const sn = Math.sin(-s.camYaw);
      const rx = dx * c - dy * sn;
      const ry = dx * sn + dy * c;
      dx = rx;
      dy = ry;
      const d = Math.hypot(dx, dy);
      if (d > maxR) {
        dx = (dx / d) * maxR;
        dy = (dy / d) * maxR;
      }
      drawIcon(ctx, half + dx, half + dy, it.color, it.label, it.r ?? 9);
    }
    drawPlayer(ctx, half, half, s.heading - s.camYaw, 11);
    // North indicator.
    const nx = Math.sin(-s.camYaw) * (half - 12);
    const ny = -Math.cos(-s.camYaw) * (half - 12);
    ctx.fillStyle = "#fff";
    ctx.font = "bold 14px Segoe UI, sans-serif";
    ctx.textAlign = "center";
    ctx.textBaseline = "middle";
    ctx.strokeStyle = "#000";
    ctx.lineWidth = 3;
    ctx.strokeText("N", half + nx, half + ny);
    ctx.fillText("N", half + nx, half + ny);
  }
}

/** Full-screen city map with click-to-set waypoint. */
export function drawBigMap(canvas: HTMLCanvasElement, cityMap: HTMLCanvasElement, city: City, s: MapState) {
  const ctx = canvas.getContext("2d")!;
  const size = canvas.width;
  const k = size / Math.max(cityMap.width, cityMap.height);
  ctx.fillStyle = "#2c6e9a";
  ctx.fillRect(0, 0, size, size);
  ctx.save();
  ctx.scale(k, k);
  ctx.drawImage(cityMap, 0, 0);
  if (s.route && s.route.length > 1) {
    ctx.strokeStyle = "#b14dff";
    ctx.lineWidth = 7;
    ctx.lineJoin = "round";
    ctx.beginPath();
    s.route.forEach((pt, i) => {
      const m = toMap(pt.x, pt.z);
      if (i === 0) ctx.moveTo(m.x, m.y);
      else ctx.lineTo(m.x, m.y);
    });
    ctx.stroke();
  }
  ctx.restore();
  const icon = (x: number, z: number, color: string, label: string, r = 11) => {
    const m = toMap(x, z);
    drawIcon(ctx, m.x * k, m.y * k, color, label, r);
  };
  for (const st of city.stations) {
    icon(st.entrance.x, st.entrance.z, ROLE_INFO[st.role].color, st.role === "police" ? "P" : st.role === "fire" ? "F" : "H", 13);
    const m = toMap(st.entrance.x, st.entrance.z);
    ctx.fillStyle = "#fff";
    ctx.font = "bold 13px Segoe UI, sans-serif";
    ctx.textAlign = "center";
    ctx.strokeStyle = "#000";
    ctx.lineWidth = 3;
    ctx.strokeText(st.name, m.x * k, m.y * k + 26);
    ctx.fillText(st.name, m.x * k, m.y * k + 26);
  }
  for (const mk of s.markers) {
    if (mk.opts.area) {
      const m = toMap(mk.x, mk.z);
      ctx.fillStyle = mk.color + "55";
      ctx.beginPath();
      ctx.arc(m.x * k, m.y * k, (mk.opts.radius ?? 30) * k, 0, Math.PI * 2);
      ctx.fill();
    } else icon(mk.x, mk.z, mk.color, mk.opts.icon ?? "!");
  }
  if (s.waypoint) icon(s.waypoint.x, s.waypoint.z, "#b14dff", "★");
  const pm = toMap(s.x, s.z);
  drawPlayer(ctx, pm.x * k, pm.y * k, s.heading, 12);
  return k;
}

export const MAP_SIZE = { w: W, h: H };
