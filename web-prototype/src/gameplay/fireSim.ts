import { Rng } from "../core/rng";
import type { Building } from "../world/cityGen";

export interface FireCell {
  x: number;
  y: number;
  z: number;
  /** Outward facing normal of the wall the flames are on. */
  nx: number;
  nz: number;
  intensity: number;
  building: number;
  everLit: boolean;
}

export interface FireSimOptions {
  growRate?: number;
  spreadRate?: number;
  spreadRadius?: number;
}

/** Cell-based fire: cells grow, spread to nearby cells and are reduced by water. */
export class FireSim {
  readonly cells: FireCell[] = [];
  private rng: Rng;
  growRate: number;
  spreadRate: number;
  spreadRadius: number;

  constructor(seed: number, opts: FireSimOptions = {}) {
    this.rng = new Rng(seed);
    this.growRate = opts.growRate ?? 0.12;
    this.spreadRate = opts.spreadRate ?? 0.05;
    this.spreadRadius = opts.spreadRadius ?? 7;
  }

  /** Adds flame anchor points on the walls (and roof edge) of a building. */
  addBuilding(b: Building, maxFloors = 3) {
    const floors = Math.max(1, Math.min(maxFloors, Math.floor(b.h / 3.2)));
    const walls = [
      { nx: 0, nz: -1, len: b.w, cx: b.x, cz: b.z - b.d / 2, ax: 1, az: 0 },
      { nx: 0, nz: 1, len: b.w, cx: b.x, cz: b.z + b.d / 2, ax: 1, az: 0 },
      { nx: -1, nz: 0, len: b.d, cx: b.x - b.w / 2, cz: b.z, ax: 0, az: 1 },
      { nx: 1, nz: 0, len: b.d, cx: b.x + b.w / 2, cz: b.z, ax: 0, az: 1 },
    ];
    for (const w of walls) {
      const n = Math.max(1, Math.min(4, Math.floor(w.len / 6)));
      for (let k = 0; k < n; k++) {
        const t = (k + 0.5) / n - 0.5;
        for (let f = 0; f < floors; f++) {
          this.cells.push({
            x: w.cx + w.ax * t * w.len + w.nx * 0.4,
            y: 1.2 + f * 3.2,
            z: w.cz + w.az * t * w.len + w.nz * 0.4,
            nx: w.nx,
            nz: w.nz,
            intensity: 0,
            building: b.id,
            everLit: false,
          });
        }
      }
    }
  }

  /** Removes every cell that doesn't pass the filter (e.g. walls the player can't reach). */
  keepCells(keep: (c: FireCell) => boolean) {
    for (let i = this.cells.length - 1; i >= 0; i--) if (!keep(this.cells[i])) this.cells.splice(i, 1);
  }

  ignite(index: number, intensity = 0.5) {
    const c = this.cells[index];
    c.intensity = Math.max(c.intensity, intensity);
    c.everLit = true;
  }

  /** Ignites the cells of a building closest to a point. */
  igniteNear(building: number, x: number, z: number, count: number) {
    const list = this.cells
      .map((c, i) => ({ c, i }))
      .filter((e) => e.c.building === building)
      .sort((a, b) => Math.hypot(a.c.x - x, a.c.z - z) + a.c.y * 0.5 - (Math.hypot(b.c.x - x, b.c.z - z) + b.c.y * 0.5));
    for (const e of list.slice(0, count)) this.ignite(e.i, 0.6);
  }

  update(dt: number) {
    const lit = this.cells.filter((c) => c.intensity > 0.05);
    for (const c of lit) {
      c.intensity = Math.min(1, c.intensity + this.growRate * dt * (0.5 + c.intensity));
    }
    for (const c of lit) {
      if (c.intensity < 0.5) continue;
      if (!this.rng.chance(this.spreadRate * c.intensity * dt * 10)) continue;
      const candidates = this.cells.filter(
        (o) => o.intensity <= 0.05 && Math.hypot(o.x - c.x, o.y - c.y, o.z - c.z) < this.spreadRadius,
      );
      if (candidates.length) {
        const o = this.rng.pick(candidates);
        o.intensity = 0.15;
        o.everLit = true;
      }
    }
  }

  /**
   * Applies a water stream. Returns how much fire was hit (for feedback).
   * The stream is a cone from (ox, oy, oz) along a normalized direction.
   */
  spray(ox: number, oy: number, oz: number, dx: number, dy: number, dz: number, range: number, power: number, dt: number): number {
    let hit = 0;
    for (const c of this.cells) {
      if (c.intensity <= 0) continue;
      const vx = c.x - ox;
      const vy = c.y - oy;
      const vz = c.z - oz;
      const d = Math.hypot(vx, vy, vz);
      if (d > range || d < 0.01) continue;
      // Generous vertical tolerance since the stream arcs.
      const along = (vx * dx + vy * dy * 0.4 + vz * dz) / d;
      if (along < 0.86) continue;
      const amount = power * dt * (1 - (d / range) * 0.5) * Math.min(1, (along - 0.86) * 12);
      c.intensity = Math.max(0, c.intensity - amount);
      if (c.intensity < 0.05) c.intensity = 0;
      hit += amount;
    }
    return hit;
  }

  totalIntensity(building?: number): number {
    let s = 0;
    for (const c of this.cells) if (building === undefined || c.building === building) s += c.intensity;
    return s;
  }

  litCount(building?: number): number {
    let n = 0;
    for (const c of this.cells) if (c.intensity > 0.05 && (building === undefined || c.building === building)) n++;
    return n;
  }

  get isOut(): boolean {
    return this.cells.every((c) => c.intensity <= 0.05);
  }
}
