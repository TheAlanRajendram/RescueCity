// Pure (render-free) helpers for the living city: sidewalk loops, crosswalks, walk signals,
// curb parking slots, bus stops and path clearance checks. Kept free of Babylon so it can be unit tested.
import { GRID, ROAD_W, type Block, type City, type District } from "../world/cityGen";
import { Rng } from "../core/rng";
import type { Vec2 } from "../core/math";
import { nearestNode } from "./roadGraph";

export type Axis = "ns" | "ew";

export const SIGNAL_TIMING = { green: 13, yellow: 3, allRed: 1.5 } as const;
const HALF_CYCLE = SIGNAL_TIMING.green + SIGNAL_TIMING.yellow + SIGNAL_TIMING.allRed;
const CYCLE = HALF_CYCLE * 2;

/** Relative pedestrian density per district. */
export const PED_WEIGHT: Record<District, number> = {
  downtown: 3,
  commercial: 2.4,
  park: 1.8,
  suburbs: 1,
  harbor: 0.55,
  industrial: 0.3,
};

export function blockPedWeight(b: Block): number {
  return b.special ? 1.4 : PED_WEIGHT[b.district];
}

/**
 * Seconds of guaranteed red left for traffic on a road of `crossedAxis` while the walk signal is on,
 * or 0 when pedestrians must not start crossing. Walking is allowed during the cross axis' green phase.
 */
export function pedWalkTime(t: number, crossedAxis: Axis): number {
  // Crossing an "ew" road needs "ns" green (t in [0, GREEN)), crossing "ns" needs "ew" green.
  const start = crossedAxis === "ew" ? 0 : HALF_CYCLE;
  const local = (((t - start) % CYCLE) + CYCLE) % CYCLE;
  if (local >= SIGNAL_TIMING.green - 2) return 0;
  return HALF_CYCLE - local;
}

// ---------------------------------------------------------------- sidewalk loops

export interface LoopPos {
  x: number;
  z: number;
  hx: number;
  hz: number;
}

export function loopLength(b: Block, inset: number): number {
  return 2 * (b.x1 - b.x0 - inset * 2 + (b.z1 - b.z0 - inset * 2));
}

/** Position on the rectangular walking loop `inset` metres inside the block edge. */
export function loopPos(b: Block, inset: number, t: number, out: LoopPos = { x: 0, z: 0, hx: 0, hz: 0 }): LoopPos {
  const x0 = b.x0 + inset;
  const z0 = b.z0 + inset;
  const w = b.x1 - b.x0 - inset * 2;
  const h = b.z1 - b.z0 - inset * 2;
  const per = 2 * (w + h);
  let s = ((t % per) + per) % per;
  if (s < w) return set(out, x0 + s, z0, 1, 0);
  s -= w;
  if (s < h) return set(out, x0 + w, z0 + s, 0, 1);
  s -= h;
  if (s < w) return set(out, x0 + w - s, z0 + h, -1, 0);
  s -= w;
  return set(out, x0, z0 + h - s, 0, -1);
}

function set(o: LoopPos, x: number, z: number, hx: number, hz: number) {
  o.x = x;
  o.z = z;
  o.hx = hx;
  o.hz = hz;
  return o;
}

/** Loop parameter of the loop point closest to (x, z). */
export function loopParam(b: Block, inset: number, x: number, z: number): number {
  const x0 = b.x0 + inset;
  const z0 = b.z0 + inset;
  const w = b.x1 - b.x0 - inset * 2;
  const h = b.z1 - b.z0 - inset * 2;
  const cx = Math.max(x0, Math.min(x0 + w, x));
  const cz = Math.max(z0, Math.min(z0 + h, z));
  // Distances to the four edges; pick the nearest edge.
  const dB = Math.abs(z - z0);
  const dR = Math.abs(x - (x0 + w));
  const dT = Math.abs(z - (z0 + h));
  const dL = Math.abs(x - x0);
  const m = Math.min(dB, dR, dT, dL);
  if (m === dB) return cx - x0;
  if (m === dR) return w + (cz - z0);
  if (m === dT) return w + h + (x0 + w - cx);
  return 2 * w + h + (z0 + h - cz);
}

// ---------------------------------------------------------------- crosswalks

export interface Crossing {
  /** Curb point on this block where people wait. */
  ax: number;
  az: number;
  /** Curb point on the neighbouring block. */
  bx: number;
  bz: number;
  /** Index of the neighbouring block. */
  to: number;
  /** Axis of the road being crossed (matches traffic signal axis). */
  axis: Axis;
}

/** Distance from the block corner to the zebra crossing (matches the road markings). */
export const CROSSWALK_INSET = 2.6;
const CURB = 0.45;

/** The (up to) 8 zebra crossings that start at a block's corners. */
export function blockCrossings(city: City, b: Block): Crossing[] {
  const out: Crossing[] = [];
  const at = (i: number, j: number) => (i >= 0 && j >= 0 && i < GRID && j < GRID ? city.blocks[j * GRID + i] : undefined);
  const xs = [b.x0 + CROSSWALK_INSET, b.x1 - CROSSWALK_INSET];
  const zs = [b.z0 + CROSSWALK_INSET, b.z1 - CROSSWALK_INSET];
  const south = at(b.i, b.j - 1);
  const north = at(b.i, b.j + 1);
  const west = at(b.i - 1, b.j);
  const east = at(b.i + 1, b.j);
  for (const x of xs) {
    if (south) out.push({ ax: x, az: b.z0 + CURB, bx: x, bz: south.z1 - CURB, to: south.index, axis: "ew" });
    if (north) out.push({ ax: x, az: b.z1 - CURB, bx: x, bz: north.z0 + CURB, to: north.index, axis: "ew" });
  }
  for (const z of zs) {
    if (west) out.push({ ax: b.x0 + CURB, az: z, bx: west.x1 - CURB, bz: z, to: west.index, axis: "ns" });
    if (east) out.push({ ax: b.x1 - CURB, az: z, bx: east.x0 + CURB, bz: z, to: east.index, axis: "ns" });
  }
  return out;
}

/** True if loop parameter `s` was passed when moving from `t0` to `t1` (both unwrapped) on a loop of length `per`. */
export function passedParam(t0: number, t1: number, s: number, per: number): boolean {
  const lo = Math.min(t0, t1);
  const hi = Math.max(t0, t1);
  if (hi - lo >= per) return true;
  const k = Math.ceil((lo - s) / per);
  const v = s + k * per;
  return v >= lo && v < hi;
}

// ---------------------------------------------------------------- curb parking and bus stops

/** Lateral distance of the curb lane (parking, bus stops) from the road centre line. */
export const CURB_LANE = ROAD_W / 2 - 1.25;
/** Lateral distance of the bus stopping position from the road centre line. */
export const BUS_STOP_LANE = ROAD_W / 2 - 1.7;

export interface CurbSpot {
  x: number;
  z: number;
  heading: number;
  block: number;
}

export interface BusStop extends CurbSpot {
  /** Lane (node ids) the stop belongs to. */
  from: number;
  to: number;
  /** Where people wait on the sidewalk. */
  wx: number;
  wz: number;
  /** Sign position. */
  sx: number;
  sz: number;
  /** > 0 while a bus is standing at the stop. */
  busTimer: number;
}

interface Edge {
  ax: number;
  az: number;
  bx: number;
  bz: number;
  /** Normal pointing from the road into the block. */
  nx: number;
  nz: number;
}

function blockEdges(b: Block): Edge[] {
  return [
    { ax: b.x0, az: b.z0, bx: b.x1, bz: b.z0, nx: 0, nz: 1 },
    { ax: b.x0, az: b.z1, bx: b.x1, bz: b.z1, nx: 0, nz: -1 },
    { ax: b.x0, az: b.z0, bx: b.x0, bz: b.z1, nx: 1, nz: 0 },
    { ax: b.x1, az: b.z0, bx: b.x1, bz: b.z1, nx: -1, nz: 0 },
  ];
}

/** Heading of right-hand traffic in the lane next to an edge with inward normal (nx, nz). */
const curbHeading = (nx: number, nz: number) => Math.atan2(-nz, nx);

/** Point in the curb lane next to edge point (x, z). */
const curbPoint = (x: number, z: number, nx: number, nz: number, lane = CURB_LANE) => ({
  x: x - nx * (ROAD_W / 2 - lane),
  z: z - nz * (ROAD_W / 2 - lane),
});

/** Bus stops on busy downtown/commercial streets. */
export function busStops(city: City, seed = 515): BusStop[] {
  const rng = new Rng(seed);
  const stops: BusStop[] = [];
  for (const b of city.blocks) {
    if (b.special || (b.district !== "downtown" && b.district !== "commercial")) continue;
    const edges = rng.shuffle(blockEdges(b)).slice(0, rng.chance(0.5) ? 2 : 1);
    for (const e of edges) {
      const mx = (e.ax + e.bx) / 2 + (e.bx - e.ax) * rng.range(-0.15, 0.15);
      const mz = (e.az + e.bz) / 2 + (e.bz - e.az) * rng.range(-0.15, 0.15);
      const p = curbPoint(mx, mz, e.nx, e.nz, BUS_STOP_LANE);
      const heading = curbHeading(e.nx, e.nz);
      const dx = Math.sin(heading);
      const dz = Math.cos(heading);
      // The road runs through the intersection nodes just beyond both corners of this edge.
      const len = Math.hypot(e.bx - e.ax, e.bz - e.az);
      const ux = (e.bx - e.ax) / len;
      const uz = (e.bz - e.az) / len;
      const h = ROAD_W / 2;
      const n0 = nearestNode(city.nodes, e.ax - e.nx * h - ux * h, e.az - e.nz * h - uz * h);
      const n1 = nearestNode(city.nodes, e.bx - e.nx * h + ux * h, e.bz - e.nz * h + uz * h);
      const forward = (n1.x - n0.x) * dx + (n1.z - n0.z) * dz > 0;
      const from = forward ? n0.id : n1.id;
      const to = forward ? n1.id : n0.id;
      stops.push({
        x: p.x, z: p.z, heading, block: b.index, from, to,
        wx: mx + e.nx * 1.3 - dx * 1.5, wz: mz + e.nz * 1.3 - dz * 1.5,
        sx: mx + e.nx * 0.5 + dx * 2.5, sz: mz + e.nz * 0.5 + dz * 2.5,
        busTimer: 0,
      });
    }
  }
  return stops;
}

const PARK_CHANCE: Record<District, number> = {
  downtown: 0.4, commercial: 0.55, suburbs: 0.5, park: 0.2, industrial: 0.3, harbor: 0.2,
};

/** Deterministic curb parking spaces (away from corners, hydrants and bus stops). */
export function parkingSlots(city: City, stops: readonly CurbSpot[] = [], seed = 99): CurbSpot[] {
  const rng = new Rng(seed);
  const slots: CurbSpot[] = [];
  const hydrants = city.props.filter((p) => p.kind === "hydrant");
  for (const b of city.blocks) {
    if (b.special) continue;
    const p = PARK_CHANCE[b.district];
    for (const e of blockEdges(b)) {
      const len = Math.hypot(e.bx - e.ax, e.bz - e.az);
      const ux = (e.bx - e.ax) / len;
      const uz = (e.bz - e.az) / len;
      const heading = curbHeading(e.nx, e.nz);
      for (let s = 16; s <= len - 16; s += 6.8) {
        if (!rng.chance(p)) continue;
        const ex = e.ax + ux * s;
        const ez = e.az + uz * s;
        const c = curbPoint(ex, ez, e.nx, e.nz);
        if (hydrants.some((h) => (h.x - ex) ** 2 + (h.z - ez) ** 2 < 4 * 4)) continue;
        if (stops.some((st) => (st.x - c.x) ** 2 + (st.z - c.z) ** 2 < 15 * 15)) continue;
        slots.push({ x: c.x, z: c.z, heading, block: b.index });
      }
    }
  }
  return slots;
}

// ---------------------------------------------------------------- path clearance

/**
 * Distance along a polyline (starting at the car position, continuing from path[startIdx + 1])
 * to the first obstacle lying within `halfWidth` of it, or Infinity if none within `maxDist`.
 */
export function obstacleAlongPath(
  path: readonly Vec2[],
  startIdx: number,
  x: number,
  z: number,
  maxDist: number,
  obstacles: readonly Vec2[],
  halfWidth: number,
): number {
  if (!obstacles.length) return Infinity;
  const r2 = (maxDist + halfWidth) ** 2;
  let best = Infinity;
  for (const o of obstacles) {
    if ((o.x - x) ** 2 + (o.z - z) ** 2 > r2) continue;
    let acc = 0;
    let px = x;
    let pz = z;
    for (let i = startIdx + 1; i < path.length && acc < maxDist; i++) {
      const q = path[i];
      const sx = q.x - px;
      const sz = q.z - pz;
      const len2 = sx * sx + sz * sz;
      if (len2 > 1e-6) {
        const len = Math.sqrt(len2);
        const t = Math.max(0, Math.min(1, ((o.x - px) * sx + (o.z - pz) * sz) / len2));
        const cx = px + sx * t - o.x;
        const cz = pz + sz * t - o.z;
        if (cx * cx + cz * cz < halfWidth * halfWidth) {
          const along = acc + t * len;
          if (along < best && along <= maxDist) best = along;
          break;
        }
        acc += len;
      }
      px = q.x;
      pz = q.z;
    }
  }
  return best;
}

/** Highest speed that still allows stopping `margin` metres before an obstacle `dist` metres ahead. */
export function stoppingSpeed(dist: number, margin: number, decel = 4): number {
  return Math.sqrt(Math.max(0, dist - margin) * 2 * decel);
}

/**
 * Picks an item by weight. `weights` must be non-negative; returns -1 when all weights are zero.
 */
export function weightedIndex(weights: readonly number[], r: number): number {
  let total = 0;
  for (const w of weights) total += w;
  if (total <= 0) return -1;
  let acc = r * total;
  for (let i = 0; i < weights.length; i++) {
    acc -= weights[i];
    if (acc < 0) return i;
  }
  return weights.length - 1;
}
