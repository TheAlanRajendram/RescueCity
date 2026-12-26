import { Rng } from "../core/rng";
import type { Role } from "../core/types";

export const GRID = 12;
export const ROAD_W = 14;
export const LANE_OFFSET = 3.4;
export const SIDEWALK = 3;
export const CELL = 124;
export const BLOCK = CELL - ROAD_W;
export const HALF = (GRID * CELL) / 2;
export const CITY_MIN = -HALF - ROAD_W / 2;
export const CITY_MAX = HALF + ROAD_W / 2;
export const WATER_Z = CITY_MIN - 26;
export const WORLD_MIN_X = CITY_MIN - 70;
export const WORLD_MAX_X = CITY_MAX + 70;
export const WORLD_MAX_Z = CITY_MAX + 70;

export const roadPos = (i: number) => i * CELL - HALF;

export type District = "downtown" | "commercial" | "suburbs" | "park" | "industrial" | "harbor";
export type BuildingKind = "tower" | "office" | "shop" | "house" | "warehouse" | "police" | "fire" | "hospital";
export type PropKind = "lamp" | "hydrant" | "bench" | "container" | "bush";

export interface AABB {
  minX: number;
  minZ: number;
  maxX: number;
  maxZ: number;
  height: number;
}

export interface Circle {
  x: number;
  z: number;
  r: number;
}

export interface Block {
  index: number;
  i: number;
  j: number;
  x0: number;
  z0: number;
  x1: number;
  z1: number;
  cx: number;
  cz: number;
  district: District;
  special?: Role;
  pond?: Circle;
}

export interface Building {
  id: number;
  x: number;
  z: number;
  w: number;
  d: number;
  h: number;
  kind: BuildingKind;
  variant: number;
  color: number;
  roof: "flat" | "gable";
  block: number;
  flammable: boolean;
}

export interface Tree {
  x: number;
  z: number;
  s: number;
  kind: number;
}

export interface Prop {
  x: number;
  z: number;
  rot: number;
  kind: PropKind;
  color: number;
  stack?: number;
}

export interface Spot {
  x: number;
  z: number;
  heading: number;
}

export interface Station {
  role: Role;
  block: number;
  building: number;
  entrance: Spot;
  vehicle: Spot;
  name: string;
}

export interface RoadNode {
  id: number;
  i: number;
  j: number;
  x: number;
  z: number;
  neighbors: number[];
}

export interface City {
  seed: number;
  blocks: Block[];
  buildings: Building[];
  trees: Tree[];
  props: Prop[];
  nodes: RoadNode[];
  stations: Station[];
  colliders: AABB[];
  circles: Circle[];
  streetNamesX: string[];
  streetNamesZ: string[];
  /** Purely decorative street furniture/landmarks (generated with a separate RNG; colliders are appended). */
  decor: Decor[];
}

export type DecorKind = "bin" | "planter" | "fountain" | "playground" | "crane";

export interface Decor {
  kind: DecorKind;
  x: number;
  z: number;
  rot: number;
}

const STREETS_X = [
  "Harbor", "Maple", "Oak", "Pine", "Cedar", "Willow", "Birch", "Elm", "Cherry", "Aspen", "Laurel", "Juniper", "Sunset",
];
const STREETS_Z = [
  "1st", "2nd", "3rd", "4th", "5th", "6th", "7th", "8th", "9th", "10th", "11th", "12th", "13th",
];

export const nodeId = (i: number, j: number) => j * (GRID + 1) + i;

const STATION_BLOCKS: Record<Role, [number, number]> = {
  police: [3, 6],
  fire: [8, 5],
  medic: [6, 8],
};

const STATION_NAMES: Record<Role, string> = {
  police: "Police Station",
  fire: "Fire Station",
  medic: "City Hospital",
};

function districtFor(i: number, j: number): District {
  const d = Math.max(Math.abs(i - (GRID - 1) / 2), Math.abs(j - (GRID - 1) / 2));
  if (j === 0 && i >= 5) return "harbor";
  if ((j <= 1 && i < 5) || (j === 1 && i >= 5)) return "industrial";
  if (d <= 1.5) return "downtown";
  if (d <= 2.5) return "commercial";
  return "suburbs";
}

export function generateCity(seed = 1337): City {
  const rng = new Rng(seed);
  const blocks: Block[] = [];
  const buildings: Building[] = [];
  const trees: Tree[] = [];
  const props: Prop[] = [];
  const colliders: AABB[] = [];
  const circles: Circle[] = [];
  const stations: Station[] = [];

  const parkSet = new Set<string>();
  const parkCandidates: [number, number][] = [
    [2, 9], [9, 9], [1, 4], [10, 3], [5, 3], [7, 10], [0, 7], [11, 7],
  ];
  for (const [i, j] of parkCandidates) parkSet.add(`${i},${j}`);
  // Central plaza park in the middle of downtown.
  parkSet.add(`5,5`);

  for (let j = 0; j < GRID; j++) {
    for (let i = 0; i < GRID; i++) {
      const x0 = roadPos(i) + ROAD_W / 2;
      const z0 = roadPos(j) + ROAD_W / 2;
      const block: Block = {
        index: blocks.length,
        i,
        j,
        x0,
        z0,
        x1: x0 + BLOCK,
        z1: z0 + BLOCK,
        cx: x0 + BLOCK / 2,
        cz: z0 + BLOCK / 2,
        district: districtFor(i, j),
      };
      for (const role of Object.keys(STATION_BLOCKS) as Role[]) {
        const [si, sj] = STATION_BLOCKS[role];
        if (si === i && sj === j) block.special = role;
      }
      if (!block.special && parkSet.has(`${i},${j}`)) block.district = "park";
      blocks.push(block);
    }
  }

  const addBuilding = (b: Omit<Building, "id">) => {
    const id = buildings.length;
    buildings.push({ ...b, id });
    colliders.push({ minX: b.x - b.w / 2, maxX: b.x + b.w / 2, minZ: b.z - b.d / 2, maxZ: b.z + b.d / 2, height: b.h });
    return id;
  };

  const addTree = (x: number, z: number, s = rng.range(0.8, 1.3)) => {
    trees.push({ x, z, s, kind: rng.int(0, 2) });
    circles.push({ x, z, r: 0.45 * s });
  };

  for (const b of blocks) {
    const ix0 = b.x0 + SIDEWALK;
    const iz0 = b.z0 + SIDEWALK;
    const inner = BLOCK - SIDEWALK * 2;

    if (b.special) {
      const role = b.special;
      const h = role === "medic" ? 26 : role === "fire" ? 12 : 14;
      const w = 74;
      const d = 42;
      const bx = b.cx;
      const bz = b.z1 - SIDEWALK - d / 2 - 4;
      const bid = addBuilding({
        x: bx, z: bz, w, d, h, kind: role === "medic" ? "hospital" : role, variant: 0, color: 0,
        roof: "flat", block: b.index, flammable: false,
      });
      const frontZ = bz - d / 2;
      stations.push({
        role,
        block: b.index,
        building: bid,
        name: STATION_NAMES[role],
        entrance: { x: bx, z: frontZ - 2.5, heading: Math.PI },
        vehicle: { x: bx + 18, z: b.z0 + SIDEWALK + 14, heading: Math.PI },
      });
      addTree(b.x0 + 8, b.z0 + 8);
      addTree(b.x1 - 8, b.z0 + 8);
      continue;
    }

    switch (b.district) {
      case "downtown":
      case "commercial": {
        const tall = b.district === "downtown";
        const n = tall ? 2 : 3;
        const lot = inner / n;
        for (let ly = 0; ly < n; ly++) {
          for (let lx = 0; lx < n; lx++) {
            const cx = ix0 + lot * (lx + 0.5);
            const cz = iz0 + lot * (ly + 0.5);
            if (!tall && lx === 1 && ly === 1) {
              // Courtyard with trees.
              addTree(cx - 6, cz - 6);
              addTree(cx + 6, cz + 6);
              props.push({ x: cx, z: cz, rot: 0, kind: "bench", color: 0 });
              continue;
            }
            if (tall && rng.chance(0.12)) {
              addTree(cx - 8, cz);
              addTree(cx + 8, cz);
              addTree(cx, cz + 8);
              continue;
            }
            const w = tall ? rng.range(34, lot - 6) : rng.range(lot - 12, lot - 3);
            const d = tall ? rng.range(34, lot - 6) : rng.range(lot - 12, lot - 3);
            const centerFactor = tall ? 1.4 - Math.max(Math.abs(b.i - 5.5), Math.abs(b.j - 5.5)) * 0.25 : 1;
            const h = tall ? rng.range(36, 110) * centerFactor : rng.range(9, 24);
            addBuilding({
              x: cx, z: cz, w, d, h,
              kind: tall ? (rng.chance(0.7) ? "tower" : "office") : "shop",
              variant: rng.int(0, 3), color: rng.int(0, 5), roof: "flat", block: b.index,
              flammable: !tall || h < 50,
            });
          }
        }
        break;
      }
      case "suburbs": {
        const n = 3;
        const lot = inner / n;
        for (let ly = 0; ly < n; ly++) {
          for (let lx = 0; lx < n; lx++) {
            const cx = ix0 + lot * (lx + 0.5);
            const cz = iz0 + lot * (ly + 0.5);
            if (lx === 1 && ly === 1) {
              for (let t = 0; t < 4; t++) addTree(cx + rng.range(-10, 10), cz + rng.range(-10, 10));
              continue;
            }
            // Push houses towards the street they face.
            const ox = lx === 0 ? -4 : lx === 2 ? 4 : 0;
            const oz = ly === 0 ? -4 : ly === 2 ? 4 : 0;
            const w = rng.range(11, 15);
            const d = rng.range(10, 13);
            addBuilding({
              x: cx + ox, z: cz + oz, w, d, h: rng.range(5.5, 7.5),
              kind: "house", variant: rng.int(0, 3), color: rng.int(0, 7), roof: "gable", block: b.index, flammable: true,
            });
            if (rng.chance(0.8)) addTree(cx - ox * 2.4 + rng.range(-3, 3), cz - oz * 2.4 + rng.range(-3, 3));
            if (rng.chance(0.6)) props.push({ x: cx - ox * 1.8, z: cz + oz * 0.5, rot: 0, kind: "bush", color: 0 });
          }
        }
        break;
      }
      case "industrial": {
        for (let k = 0; k < 2; k++) {
          const cz = iz0 + inner * (k === 0 ? 0.27 : 0.73);
          const w = rng.range(64, 84);
          const d = rng.range(32, 40);
          addBuilding({
            x: b.cx + rng.range(-6, 6), z: cz, w, d, h: rng.range(9, 15),
            kind: "warehouse", variant: rng.int(0, 2), color: rng.int(0, 3), roof: "flat", block: b.index, flammable: true,
          });
        }
        break;
      }
      case "harbor": {
        addBuilding({
          x: b.cx, z: b.z1 - SIDEWALK - 20, w: rng.range(70, 90), d: 32, h: rng.range(10, 14),
          kind: "warehouse", variant: rng.int(0, 2), color: rng.int(0, 3), roof: "flat", block: b.index, flammable: true,
        });
        for (let row = 0; row < 3; row++) {
          for (let c = 0; c < 6; c++) {
            if (rng.chance(0.25)) continue;
            const x = ix0 + 10 + c * 15;
            const z = iz0 + 8 + row * 9;
            const stack = rng.int(1, 3);
            props.push({ x, z, rot: 0, kind: "container", color: rng.int(0, 5), stack });
            colliders.push({ minX: x - 6.1, maxX: x + 6.1, minZ: z - 1.25, maxZ: z + 1.25, height: stack * 2.6 });
          }
        }
        break;
      }
      case "park": {
        const hasPond = rng.chance(0.6);
        if (hasPond) b.pond = { x: b.cx + rng.range(-12, 12), z: b.cz + rng.range(-12, 12), r: rng.range(12, 18) };
        let placed = 0;
        for (let t = 0; t < 120 && placed < 34; t++) {
          const x = rng.range(ix0 + 3, ix0 + inner - 3);
          const z = rng.range(iz0 + 3, iz0 + inner - 3);
          // Keep the central cross paths clear.
          if (Math.abs(x - b.cx) < 4 || Math.abs(z - b.cz) < 4) continue;
          if (b.pond && Math.hypot(x - b.pond.x, z - b.pond.z) < b.pond.r + 3) continue;
          if (trees.some((tr) => Math.abs(tr.x - x) < 6 && Math.abs(tr.z - z) < 6)) continue;
          addTree(x, z, rng.range(1, 1.6));
          placed++;
        }
        for (const [dx, dz, rot] of [[-8, 6, 0], [8, -6, Math.PI], [6, 8, Math.PI / 2], [-6, -8, -Math.PI / 2]] as const) {
          props.push({ x: b.cx + dx, z: b.cz + dz, rot, kind: "bench", color: 0 });
        }
        break;
      }
    }
  }

  // Street furniture along sidewalks.
  for (const b of blocks) {
    const edges: { ax: number; az: number; bx: number; bz: number; nx: number; nz: number }[] = [
      { ax: b.x0, az: b.z0, bx: b.x1, bz: b.z0, nx: 0, nz: -1 },
      { ax: b.x0, az: b.z1, bx: b.x1, bz: b.z1, nx: 0, nz: 1 },
      { ax: b.x0, az: b.z0, bx: b.x0, bz: b.z1, nx: -1, nz: 0 },
      { ax: b.x1, az: b.z0, bx: b.x1, bz: b.z1, nx: 1, nz: 0 },
    ];
    for (const e of edges) {
      const len = Math.hypot(e.bx - e.ax, e.bz - e.az);
      const dx = (e.bx - e.ax) / len;
      const dz = (e.bz - e.az) / len;
      for (let s = 15; s < len - 10; s += 32) {
        const x = e.ax + dx * s - e.nx * 0.8;
        const z = e.az + dz * s - e.nz * 0.8;
        props.push({ x, z, rot: Math.atan2(e.nx, e.nz), kind: "lamp", color: 0 });
        circles.push({ x, z, r: 0.18 });
      }
    }
    const corner = rng.int(0, 3);
    const hx = corner % 2 === 0 ? b.x0 + 6 : b.x1 - 6;
    const hz = corner < 2 ? b.z0 + 1.2 : b.z1 - 1.2;
    props.push({ x: hx, z: hz, rot: 0, kind: "hydrant", color: 0 });
    circles.push({ x: hx, z: hz, r: 0.25 });
  }

  // Trees around the outskirts.
  for (let t = 0; t < 260; t++) {
    const side = rng.int(0, 2);
    const along = rng.range(WORLD_MIN_X + 5, WORLD_MAX_X - 5);
    const depth = rng.range(12, 62);
    if (side === 0) addTree(along, CITY_MAX + depth, rng.range(1.1, 1.8));
    else if (side === 1) addTree(CITY_MIN - depth, rng.range(WATER_Z + 5, WORLD_MAX_Z - 5), rng.range(1.1, 1.8));
    else addTree(CITY_MAX + depth, rng.range(WATER_Z + 5, WORLD_MAX_Z - 5), rng.range(1.1, 1.8));
  }

  // World boundary walls (invisible).
  const wallH = 50;
  colliders.push({ minX: WORLD_MIN_X - 10, maxX: WORLD_MIN_X, minZ: WATER_Z - 50, maxZ: WORLD_MAX_Z + 10, height: wallH });
  colliders.push({ minX: WORLD_MAX_X, maxX: WORLD_MAX_X + 10, minZ: WATER_Z - 50, maxZ: WORLD_MAX_Z + 10, height: wallH });
  colliders.push({ minX: WORLD_MIN_X, maxX: WORLD_MAX_X, minZ: WORLD_MAX_Z, maxZ: WORLD_MAX_Z + 10, height: wallH });
  colliders.push({ minX: WORLD_MIN_X, maxX: WORLD_MAX_X, minZ: WATER_Z - 10, maxZ: WATER_Z + 0.5, height: 1.2 });

  const nodes: RoadNode[] = [];
  for (let j = 0; j <= GRID; j++) {
    for (let i = 0; i <= GRID; i++) {
      const neighbors: number[] = [];
      if (i > 0) neighbors.push(nodeId(i - 1, j));
      if (i < GRID) neighbors.push(nodeId(i + 1, j));
      if (j > 0) neighbors.push(nodeId(i, j - 1));
      if (j < GRID) neighbors.push(nodeId(i, j + 1));
      nodes.push({ id: nodeId(i, j), i, j, x: roadPos(i), z: roadPos(j), neighbors });
    }
  }

  return {
    seed,
    blocks,
    buildings,
    trees,
    props,
    nodes,
    stations,
    colliders,
    circles,
    streetNamesX: STREETS_X.map((n) => `${n} Street`),
    streetNamesZ: STREETS_Z.map((n) => `${n} Avenue`),
    decor: generateDecor(seed, blocks, trees, colliders, circles),
  };
}

/**
 * Decorative props (bins, planters, a plaza fountain, a playground, harbor cranes).
 * Uses its own RNG so the main city layout is unaffected; colliders are only appended.
 */
function generateDecor(seed: number, blocks: Block[], trees: Tree[], colliders: AABB[], circles: Circle[]): Decor[] {
  const rng = new Rng(seed * 31 + 7);
  const decor: Decor[] = [];
  for (const b of blocks) {
    if (b.special || (b.district !== "downtown" && b.district !== "commercial")) continue;
    const edges = [
      { ax: b.x0, az: b.z0, bx: b.x1, bz: b.z0, nx: 0, nz: -1 },
      { ax: b.x0, az: b.z1, bx: b.x1, bz: b.z1, nx: 0, nz: 1 },
      { ax: b.x0, az: b.z0, bx: b.x0, bz: b.z1, nx: -1, nz: 0 },
      { ax: b.x1, az: b.z0, bx: b.x1, bz: b.z1, nx: 1, nz: 0 },
    ];
    for (const e of edges) {
      const len = Math.hypot(e.bx - e.ax, e.bz - e.az);
      const dx = (e.bx - e.ax) / len;
      const dz = (e.bz - e.az) / len;
      const rot = Math.atan2(e.nx, e.nz);
      // Between the street lamps (which sit at 15, 47, 79 m) and away from mid-edge bus stops.
      const at = (s: number, inset: number) => ({ x: e.ax + dx * s - e.nx * inset, z: e.az + dz * s - e.nz * inset });
      if (rng.chance(0.75)) {
        const p = at(31, 0.75);
        decor.push({ kind: "bin", x: p.x, z: p.z, rot });
        circles.push({ x: p.x, z: p.z, r: 0.32 });
      }
      if (b.district === "commercial" || rng.chance(0.5)) {
        const p = at(95, 0.9);
        decor.push({ kind: "planter", x: p.x, z: p.z, rot });
        circles.push({ x: p.x, z: p.z, r: 0.6 });
      }
    }
  }

  const parks = blocks.filter((b) => b.district === "park");
  const center = (GRID - 1) / 2;
  parks.sort((a, b) => Math.hypot(a.i - center, a.j - center) - Math.hypot(b.i - center, b.j - center));
  const fountainBlock = parks.find((b) => !b.pond || Math.hypot(b.pond.x - b.cx, b.pond.z - b.cz) > b.pond.r + 6);
  if (fountainBlock) {
    decor.push({ kind: "fountain", x: fountainBlock.cx, z: fountainBlock.cz, rot: 0 });
    circles.push({ x: fountainBlock.cx, z: fountainBlock.cz, r: 3.3 });
  }
  // Playground: 12 x 9 m footprint in a park quadrant free of trees and ponds.
  outer: for (const b of parks) {
    if (b === fountainBlock) continue;
    for (const [qx, qz] of [[1, 1], [-1, 1], [1, -1], [-1, -1]]) {
      for (const off of [20, 28, 14]) {
        const x = b.cx + qx * off;
        const z = b.cz + qz * off;
        const clear = (px: number, pz: number, r: number) =>
          Math.abs(px - x) > 6 + r + 1 || Math.abs(pz - z) > 4.5 + r + 1;
        if (!trees.every((t) => clear(t.x, t.z, 0.6 * t.s * 2))) continue;
        if (b.pond && !clear(b.pond.x, b.pond.z, b.pond.r)) continue;
        const rot = qx > 0 ? 0 : Math.PI;
        decor.push({ kind: "playground", x, z, rot });
        // Swing frame posts and the slide body (local layout mirrored by rot = PI).
        const s = Math.cos(rot);
        for (const px of [-5.2, -0.8]) for (const pz of [-1.4, 1.4]) circles.push({ x: x + px * s, z: z + pz * s, r: 0.2 });
        colliders.push({ minX: x + Math.min(1.6 * s, 4.4 * s), maxX: x + Math.max(1.6 * s, 4.4 * s), minZ: z - 0.8, maxZ: z + 0.8, height: 2.6 });
        break outer;
      }
    }
  }

  // Harbor gantry cranes on the quay (legs at both quay edges, boom over the water).
  const harbor = blocks.filter((b) => b.district === "harbor");
  if (harbor.length) {
    const minX = Math.min(...harbor.map((b) => b.x0)) + 30;
    const maxX = Math.max(...harbor.map((b) => b.x1)) - 30;
    const n = 3;
    for (let k = 0; k < n; k++) {
      const x = minX + ((maxX - minX) * (k + 0.5)) / n + rng.range(-20, 20);
      decor.push({ kind: "crane", x, z: WATER_Z + 12, rot: 0 });
      for (const lx of [-7, 7]) {
        for (const lz of [-9.5, 9.5]) {
          const cx = x + lx;
          const cz = WATER_Z + 12 + lz;
          colliders.push({ minX: cx - 0.7, maxX: cx + 0.7, minZ: cz - 0.7, maxZ: cz + 0.7, height: 40 });
        }
      }
    }
  }
  return decor;
}

/** Human-friendly location like "Maple Street & 4th Avenue". */
export function describeLocation(city: City, x: number, z: number): string {
  const i = Math.max(0, Math.min(GRID, Math.round((x + HALF) / CELL)));
  const j = Math.max(0, Math.min(GRID, Math.round((z + HALF) / CELL)));
  return `${city.streetNamesX[j]} & ${city.streetNamesZ[i]}`;
}

export function blockAt(city: City, x: number, z: number): Block | undefined {
  const i = Math.floor((x + HALF) / CELL);
  const j = Math.floor((z + HALF) / CELL);
  if (i < 0 || j < 0 || i >= GRID || j >= GRID) return undefined;
  const b = city.blocks[j * GRID + i];
  if (x < b.x0 || x > b.x1 || z < b.z0 || z > b.z1) return undefined;
  return b;
}

/** True when the point lies on a road surface (between blocks, inside the city). */
export function isOnRoad(x: number, z: number): boolean {
  if (x < CITY_MIN || x > CITY_MAX || z < CITY_MIN || z > CITY_MAX) return false;
  const fx = (((x + HALF + ROAD_W / 2) % CELL) + CELL) % CELL;
  const fz = (((z + HALF + ROAD_W / 2) % CELL) + CELL) % CELL;
  return fx < ROAD_W || fz < ROAD_W;
}

export function stationFor(city: City, role: Role): Station {
  return city.stations.find((s) => s.role === role)!;
}
