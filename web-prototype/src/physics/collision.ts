import type { AABB, Circle } from "../world/cityGen";

export interface Contact {
  nx: number;
  nz: number;
  depth: number;
}

const CELL_SIZE = 32;

/** Static collision world for the flat city: axis-aligned boxes and circles in a spatial hash. */
export class CollisionWorld {
  private boxGrid = new Map<number, AABB[]>();
  private circleGrid = new Map<number, Circle[]>();
  readonly boxes: AABB[] = [];

  constructor(boxes: AABB[], circles: Circle[]) {
    for (const b of boxes) this.addBox(b);
    for (const c of circles) this.addCircle(c);
  }

  private key(cx: number, cz: number) {
    return (cx + 1000) * 4096 + (cz + 1000);
  }

  addBox(b: AABB) {
    this.boxes.push(b);
    const x0 = Math.floor(b.minX / CELL_SIZE);
    const x1 = Math.floor(b.maxX / CELL_SIZE);
    const z0 = Math.floor(b.minZ / CELL_SIZE);
    const z1 = Math.floor(b.maxZ / CELL_SIZE);
    for (let x = x0; x <= x1; x++) {
      for (let z = z0; z <= z1; z++) {
        const k = this.key(x, z);
        let arr = this.boxGrid.get(k);
        if (!arr) this.boxGrid.set(k, (arr = []));
        arr.push(b);
      }
    }
  }

  addCircle(c: Circle) {
    const k = this.key(Math.floor(c.x / CELL_SIZE), Math.floor(c.z / CELL_SIZE));
    let arr = this.circleGrid.get(k);
    if (!arr) this.circleGrid.set(k, (arr = []));
    arr.push(c);
  }

  removeBox(b: AABB) {
    const i = this.boxes.indexOf(b);
    if (i >= 0) this.boxes.splice(i, 1);
    for (const arr of this.boxGrid.values()) {
      const k = arr.indexOf(b);
      if (k >= 0) arr.splice(k, 1);
    }
  }

  /**
   * Pushes a circle out of all overlapping static shapes.
   * Returns the accumulated contact (normal points away from the obstacle), or null.
   */
  resolveCircle(pos: { x: number; z: number }, r: number, y = 0): Contact | null {
    let total: Contact | null = null;
    const cx0 = Math.floor((pos.x - r) / CELL_SIZE);
    const cx1 = Math.floor((pos.x + r) / CELL_SIZE);
    const cz0 = Math.floor((pos.z - r) / CELL_SIZE);
    const cz1 = Math.floor((pos.z + r) / CELL_SIZE);
    for (let gx = cx0; gx <= cx1; gx++) {
      for (let gz = cz0; gz <= cz1; gz++) {
        const k = this.key(gx, gz);
        const boxes = this.boxGrid.get(k);
        if (boxes) {
          for (const b of boxes) {
            if (y > b.height) continue;
            const c = circleVsBox(pos.x, pos.z, r, b);
            if (c) {
              pos.x += c.nx * c.depth;
              pos.z += c.nz * c.depth;
              total = accumulate(total, c);
            }
          }
        }
        const circles = this.circleGrid.get(k);
        if (circles) {
          for (const o of circles) {
            const dx = pos.x - o.x;
            const dz = pos.z - o.z;
            const d2 = dx * dx + dz * dz;
            const rr = r + o.r;
            if (d2 < rr * rr && d2 > 1e-8) {
              const d = Math.sqrt(d2);
              const c = { nx: dx / d, nz: dz / d, depth: rr - d };
              pos.x += c.nx * c.depth;
              pos.z += c.nz * c.depth;
              total = accumulate(total, c);
            }
          }
        }
      }
    }
    return total;
  }

  /** True if the segment between two points is blocked by a box taller than y. */
  segmentBlocked(ax: number, az: number, bx: number, bz: number, y: number): number {
    // Returns the fraction [0..1] along the segment of the first hit, or 1 if clear.
    let best = 1;
    const minX = Math.min(ax, bx);
    const maxX = Math.max(ax, bx);
    const minZ = Math.min(az, bz);
    const maxZ = Math.max(az, bz);
    const seen = new Set<AABB>();
    for (let gx = Math.floor(minX / CELL_SIZE); gx <= Math.floor(maxX / CELL_SIZE); gx++) {
      for (let gz = Math.floor(minZ / CELL_SIZE); gz <= Math.floor(maxZ / CELL_SIZE); gz++) {
        const boxes = this.boxGrid.get(this.key(gx, gz));
        if (!boxes) continue;
        for (const b of boxes) {
          if (seen.has(b) || b.height < y) continue;
          seen.add(b);
          const t = segmentVsBox(ax, az, bx, bz, b);
          if (t < best) best = t;
        }
      }
    }
    return best;
  }

  pointInsideBox(x: number, z: number): AABB | undefined {
    const boxes = this.boxGrid.get(this.key(Math.floor(x / CELL_SIZE), Math.floor(z / CELL_SIZE)));
    return boxes?.find((b) => x > b.minX && x < b.maxX && z > b.minZ && z < b.maxZ);
  }
}

function accumulate(total: Contact | null, c: Contact): Contact {
  if (!total) return { ...c };
  const nx = total.nx * total.depth + c.nx * c.depth;
  const nz = total.nz * total.depth + c.nz * c.depth;
  const len = Math.hypot(nx, nz) || 1;
  return { nx: nx / len, nz: nz / len, depth: Math.max(total.depth, c.depth) };
}

export function circleVsBox(x: number, z: number, r: number, b: AABB): Contact | null {
  const qx = Math.max(b.minX, Math.min(x, b.maxX));
  const qz = Math.max(b.minZ, Math.min(z, b.maxZ));
  const dx = x - qx;
  const dz = z - qz;
  const d2 = dx * dx + dz * dz;
  if (d2 > r * r) return null;
  if (d2 > 1e-8) {
    const d = Math.sqrt(d2);
    return { nx: dx / d, nz: dz / d, depth: r - d };
  }
  // Center is inside the box: push out along the shallowest axis.
  const left = x - b.minX;
  const right = b.maxX - x;
  const down = z - b.minZ;
  const up = b.maxZ - z;
  const m = Math.min(left, right, down, up);
  if (m === left) return { nx: -1, nz: 0, depth: left + r };
  if (m === right) return { nx: 1, nz: 0, depth: right + r };
  if (m === down) return { nx: 0, nz: -1, depth: down + r };
  return { nx: 0, nz: 1, depth: up + r };
}

function segmentVsBox(ax: number, az: number, bx: number, bz: number, b: AABB): number {
  let t0 = 0;
  let t1 = 1;
  const dx = bx - ax;
  const dz = bz - az;
  const clip = (p: number, q: number) => {
    if (Math.abs(p) < 1e-9) return q >= 0;
    const t = q / p;
    if (p < 0) {
      if (t > t1) return false;
      if (t > t0) t0 = t;
    } else {
      if (t < t0) return false;
      if (t < t1) t1 = t;
    }
    return true;
  };
  if (clip(-dx, ax - b.minX) && clip(dx, b.maxX - ax) && clip(-dz, az - b.minZ) && clip(dz, b.maxZ - az)) {
    return t0;
  }
  return 1;
}
