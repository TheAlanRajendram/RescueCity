import { Color3, Matrix, Mesh, Vector3, VertexData, type Scene } from "@babylonjs/core";

/** Linear RGB triple used for vertex colors. */
export type RGB = [number, number, number];
export type P2 = [number, number];
export type P3 = [number, number, number];

export const rgb = (hex: string, k = 1): RGB => {
  const c = Color3.FromHexString(hex);
  return [c.r * k, c.g * k, c.b * k];
};
export const grey = (v: number): RGB => [v, v, v];

const tmpP = new Vector3();
const tmpN = new Vector3();
const DEG = Math.PI / 180;

/** Matrix for translation + yaw/pitch/roll rotation (Babylon convention). */
export function place(x: number, y: number, z: number, rx = 0, ry = 0, rz = 0): Matrix {
  return Matrix.RotationYawPitchRoll(ry, rx, rz).multiply(Matrix.Translation(x, y, z));
}

/** Simple ear clipping for a simple (non self-intersecting) polygon. Returns index triples. */
export function earcut2(poly: P2[]): number[] {
  const n = poly.length;
  if (n < 3) return [];
  let area = 0;
  for (let i = 0; i < n; i++) {
    const a = poly[i];
    const b = poly[(i + 1) % n];
    area += a[0] * b[1] - b[0] * a[1];
  }
  const sign = area > 0 ? 1 : -1;
  const idx = poly.map((_, i) => i);
  const out: number[] = [];
  const cross = (o: P2, a: P2, b: P2) => (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0]);
  const inside = (p: P2, a: P2, b: P2, c: P2) => {
    const d1 = cross(a, b, p) * sign;
    const d2 = cross(b, c, p) * sign;
    const d3 = cross(c, a, p) * sign;
    return d1 > 1e-9 && d2 > 1e-9 && d3 > 1e-9;
  };
  let guard = 0;
  while (idx.length > 3 && guard++ < 5000) {
    let clipped = false;
    for (let i = 0; i < idx.length; i++) {
      const i0 = idx[(i + idx.length - 1) % idx.length];
      const i1 = idx[i];
      const i2 = idx[(i + 1) % idx.length];
      const a = poly[i0];
      const b = poly[i1];
      const c = poly[i2];
      if (cross(a, b, c) * sign <= 1e-10) continue;
      let ok = true;
      for (const j of idx) {
        if (j === i0 || j === i1 || j === i2) continue;
        if (inside(poly[j], a, b, c)) {
          ok = false;
          break;
        }
      }
      if (!ok) continue;
      out.push(i0, i1, i2);
      idx.splice(i, 1);
      clipped = true;
      break;
    }
    if (!clipped) {
      // Degenerate leftovers: fan them.
      for (let i = 1; i < idx.length - 1; i++) out.push(idx[0], idx[i], idx[i + 1]);
      return out;
    }
  }
  if (idx.length === 3) out.push(idx[0], idx[1], idx[2]);
  return out;
}

/** Signed area of a 2D polygon (positive = counter-clockwise). */
function area2(poly: P2[]) {
  let a = 0;
  for (let i = 0; i < poly.length; i++) {
    const p = poly[i];
    const q = poly[(i + 1) % poly.length];
    a += p[0] * q[1] - q[0] * p[1];
  }
  return a / 2;
}

export interface ExtrudeOpts {
  /** Chamfer size of the side edges. */
  bevel?: number;
  /** Narrows the solid towards the top: half-width shrinks by `amount` between y0 and y1. */
  tumble?: { y0: number; y1: number; amount: number };
  /** Max angle (degrees) between profile edges that is shaded smooth. */
  smooth?: number;
  /** Center of the extrusion along x. */
  x?: number;
}

/**
 * Procedural geometry accumulator with vertex colors. Primitives are emitted in the current
 * transform and triangles are auto-oriented to match their normals (Babylon front-face convention).
 */
export class Geo {
  readonly pos: number[] = [];
  readonly nrm: number[] = [];
  readonly col: number[] = [];
  readonly idx: number[] = [];
  color: RGB = [1, 1, 1];
  private mat: Matrix | null = null;
  private stack: (Matrix | null)[] = [];

  c(color: RGB | string): this {
    this.color = typeof color === "string" ? rgb(color) : color;
    return this;
  }

  /** Runs `fn` with an extra local transform applied to everything it emits. */
  with(m: Matrix, fn: () => void): this {
    this.stack.push(this.mat);
    this.mat = this.mat ? m.multiply(this.mat) : m;
    fn();
    this.mat = this.stack.pop() ?? null;
    return this;
  }

  at(x: number, y: number, z: number, fn: () => void, rx = 0, ry = 0, rz = 0): this {
    return this.with(place(x, y, z, rx, ry, rz), fn);
  }

  /** Mirrors emitted geometry across x = 0 (call fn twice: original + mirrored). */
  mirrorX(fn: (side: number) => void): this {
    fn(1);
    this.with(Matrix.Scaling(-1, 1, 1), () => fn(-1));
    return this;
  }

  vert(x: number, y: number, z: number, nx: number, ny: number, nz: number): number {
    if (this.mat) {
      Vector3.TransformCoordinatesFromFloatsToRef(x, y, z, this.mat, tmpP);
      Vector3.TransformNormalFromFloatsToRef(nx, ny, nz, this.mat, tmpN);
      tmpN.normalize();
      this.pos.push(tmpP.x, tmpP.y, tmpP.z);
      this.nrm.push(tmpN.x, tmpN.y, tmpN.z);
    } else {
      const l = Math.hypot(nx, ny, nz) || 1;
      this.pos.push(x, y, z);
      this.nrm.push(nx / l, ny / l, nz / l);
    }
    this.col.push(this.color[0], this.color[1], this.color[2], 1);
    return this.pos.length / 3 - 1;
  }

  /** Adds a triangle, flipping it if needed so its winding agrees with the vertex normals. */
  tri(a: number, b: number, c: number) {
    const p = this.pos;
    const n = this.nrm;
    const ax = p[a * 3], ay = p[a * 3 + 1], az = p[a * 3 + 2];
    const e1x = p[b * 3] - ax, e1y = p[b * 3 + 1] - ay, e1z = p[b * 3 + 2] - az;
    const e2x = p[c * 3] - ax, e2y = p[c * 3 + 1] - ay, e2z = p[c * 3 + 2] - az;
    const cx = e1y * e2z - e1z * e2y;
    const cy = e1z * e2x - e1x * e2z;
    const cz = e1x * e2y - e1y * e2x;
    const nx = n[a * 3] + n[b * 3] + n[c * 3];
    const ny = n[a * 3 + 1] + n[b * 3 + 1] + n[c * 3 + 1];
    const nz = n[a * 3 + 2] + n[b * 3 + 2] + n[c * 3 + 2];
    // Babylon's front faces have (b-a)x(c-a) opposite to the normal.
    if (cx * nx + cy * ny + cz * nz > 0) this.idx.push(a, c, b);
    else this.idx.push(a, b, c);
  }

  quad(a: number, b: number, c: number, d: number) {
    this.tri(a, b, c);
    this.tri(a, c, d);
  }

  /**
   * Extrudes a closed 2D profile given in the (z, y) plane along x, with chamfered side edges.
   * `halfW` is the half width at the bottom (before tumble).
   */
  extrude(profile: P2[], halfW: number, o: ExtrudeOpts = {}): this {
    let prof = profile;
    if (area2(prof) < 0) prof = [...prof].reverse();
    const n = prof.length;
    const b = Math.min(o.bevel ?? 0, halfW * 0.45);
    const cx = o.x ?? 0;
    const smoothCos = Math.cos((o.smooth ?? 35) * DEG);
    // Outward edge normals (profile is CCW in (z,y): outward = (dy, -dz)).
    const en: P2[] = [];
    for (let i = 0; i < n; i++) {
      const p = prof[i];
      const q = prof[(i + 1) % n];
      const dz = q[0] - p[0];
      const dy = q[1] - p[1];
      const l = Math.hypot(dz, dy) || 1;
      en.push([dy / l, -dz / l]);
    }
    // Inset profile (for the side caps) using miter offsets.
    const inset: P2[] = prof.map((p, i) => {
      const n1 = en[(i + n - 1) % n];
      const n2 = en[i];
      const dot = n1[0] * n2[0] + n1[1] * n2[1];
      let mz = (n1[0] + n2[0]) / (1 + dot);
      let my = (n1[1] + n2[1]) / (1 + dot);
      const ml = Math.hypot(mz, my);
      if (ml > 2.5) {
        mz *= 2.5 / ml;
        my *= 2.5 / ml;
      }
      return [p[0] - mz * b, p[1] - my * b];
    });
    const t = o.tumble;
    const hwAt = (y: number) => {
      if (!t) return halfW;
      const k = Math.min(1, Math.max(0, (y - t.y0) / (t.y1 - t.y0)));
      return halfW - t.amount * k;
    };
    const capSlope = t ? t.amount / (t.y1 - t.y0) : 0;
    // Per-vertex normals for each edge end (smooth if edges are nearly parallel).
    const vn = (i: number, edge: number): P2 => {
      const prev = en[(i + n - 1) % n];
      const next = en[i];
      if (prev[0] * next[0] + prev[1] * next[1] < smoothCos) return en[edge];
      const z = prev[0] + next[0];
      const y = prev[1] + next[1];
      const l = Math.hypot(z, y) || 1;
      return [z / l, y / l];
    };
    for (let i = 0; i < n; i++) {
      const j = (i + 1) % n;
      const ni = vn(i, i);
      const nj = vn(j, i);
      // Main band between the chamfers.
      const a0 = this.vert(cx - hwAt(prof[i][1]) + b, prof[i][1], prof[i][0], 0, ni[1], ni[0]);
      const a1 = this.vert(cx - hwAt(prof[j][1]) + b, prof[j][1], prof[j][0], 0, nj[1], nj[0]);
      const a2 = this.vert(cx + hwAt(prof[j][1]) - b, prof[j][1], prof[j][0], 0, nj[1], nj[0]);
      const a3 = this.vert(cx + hwAt(prof[i][1]) - b, prof[i][1], prof[i][0], 0, ni[1], ni[0]);
      this.quad(a0, a1, a2, a3);
      if (b > 0) {
        for (const s of [-1, 1]) {
          // Blend cap and band normals across the chamfer so edges read as rounded.
          const mk = (k: number, nrm: P2) => {
            const blend = (w: number): P3 => [s * w, capSlope * w + nrm[1] * (1 - w), nrm[0] * (1 - w)];
            const cn = blend(0.62);
            const bn = blend(0.3);
            const capV = this.vert(cx + s * hwAt(inset[k][1]), inset[k][1], inset[k][0], cn[0], cn[1], cn[2]);
            const bandV = this.vert(cx + s * (hwAt(prof[k][1]) - b), prof[k][1], prof[k][0], bn[0], bn[1], bn[2]);
            return [capV, bandV];
          };
          const [ci, bi] = mk(i, ni);
          const [cj, bj] = mk(j, nj);
          this.quad(ci, cj, bj, bi);
        }
      }
    }
    // Side caps.
    const capPoly = b > 0 ? inset : prof;
    const tris = earcut2(capPoly);
    for (const s of [-1, 1]) {
      const base = capPoly.map((p) => this.vert(cx + s * hwAt(p[1]), p[1], p[0], s, capSlope, 0));
      for (let k = 0; k < tris.length; k += 3) this.tri(base[tris[k]], base[tris[k + 1]], base[tris[k + 2]]);
    }
    return this;
  }

  /** Box centered at (x,y,z) with optional chamfer. */
  box(w: number, h: number, d: number, x = 0, y = 0, z = 0, bevel = 0): this {
    if (bevel > 0) {
      const b = Math.min(bevel, h * 0.45, d * 0.45);
      const hy = h / 2;
      const hz = d / 2;
      const prof: P2[] = [
        [-hz + b, -hy], [hz - b, -hy], [hz, -hy + b], [hz, hy - b], [hz - b, hy], [-hz + b, hy], [-hz, hy - b], [-hz, -hy + b],
      ];
      return this.at(0, y, z, () => this.extrude(prof, w / 2, { bevel: b, smooth: 50, x }));
    }
    const hx = w / 2, hy = h / 2, hz = d / 2;
    const faces: [P3, P3[]][] = [
      [[1, 0, 0], [[hx, -hy, -hz], [hx, hy, -hz], [hx, hy, hz], [hx, -hy, hz]]],
      [[-1, 0, 0], [[-hx, -hy, -hz], [-hx, -hy, hz], [-hx, hy, hz], [-hx, hy, -hz]]],
      [[0, 1, 0], [[-hx, hy, -hz], [-hx, hy, hz], [hx, hy, hz], [hx, hy, -hz]]],
      [[0, -1, 0], [[-hx, -hy, -hz], [hx, -hy, -hz], [hx, -hy, hz], [-hx, -hy, hz]]],
      [[0, 0, 1], [[-hx, -hy, hz], [hx, -hy, hz], [hx, hy, hz], [-hx, hy, hz]]],
      [[0, 0, -1], [[-hx, -hy, -hz], [-hx, hy, -hz], [hx, hy, -hz], [hx, -hy, -hz]]],
    ];
    for (const [nn, vs] of faces) {
      const ids = vs.map((v) => this.vert(v[0] + x, v[1] + y, v[2] + z, nn[0], nn[1], nn[2]));
      this.quad(ids[0], ids[1], ids[2], ids[3]);
    }
    return this;
  }

  /**
   * Surface of revolution around the y axis. Profile points are [radius, y]. `sx`/`sz` scale the
   * cross-section into an ellipse. Ends with radius 0 close the shape.
   */
  lathe(profile: P2[], seg = 12, o: { sx?: number; sz?: number; smooth?: number; arc?: number; arc0?: number } = {}): this {
    const sx = o.sx ?? 1;
    const sz = o.sz ?? 1;
    const arc = o.arc ?? Math.PI * 2;
    const arc0 = o.arc0 ?? 0;
    const full = arc >= Math.PI * 2 - 1e-6;
    const smoothCos = Math.cos((o.smooth ?? 40) * DEG);
    const n = profile.length;
    const en: P2[] = [];
    for (let i = 0; i < n - 1; i++) {
      const dr = profile[i + 1][0] - profile[i][0];
      const dy = profile[i + 1][1] - profile[i][1];
      const l = Math.hypot(dr, dy) || 1;
      en.push([dy / l, -dr / l]);
    }
    // Make normals point outward: profile ordered bottom-to-top gives outward (dy,-dr).
    const vn = (i: number, edge: number): P2 => {
      const prev = en[i - 1];
      const next = en[i];
      if (!prev || !next || prev[0] * next[0] + prev[1] * next[1] < smoothCos) return en[edge];
      const r = prev[0] + next[0];
      const y = prev[1] + next[1];
      const l = Math.hypot(r, y) || 1;
      return [r / l, y / l];
    };
    const cols = full ? seg : seg + 1;
    for (let e = 0; e < n - 1; e++) {
      const rows: number[][] = [];
      for (const [k, edge] of [[e, e], [e + 1, e]] as const) {
        const p = profile[k];
        const nn = vn(k, edge);
        const row: number[] = [];
        for (let s = 0; s < cols; s++) {
          const a = arc0 + (arc * s) / seg;
          const ca = Math.cos(a);
          const sa = Math.sin(a);
          row.push(this.vert(p[0] * ca * sx, p[1], p[0] * sa * sz, (nn[0] * ca) / sx, nn[1], (nn[0] * sa) / sz));
        }
        rows.push(row);
      }
      for (let s = 0; s < seg; s++) {
        const s1 = full ? (s + 1) % seg : s + 1;
        const a = rows[0][s], b = rows[0][s1], c = rows[1][s1], d = rows[1][s];
        if (profile[e][0] < 1e-6) this.tri(a, c, d);
        else if (profile[e + 1][0] < 1e-6) this.tri(a, b, c);
        else this.quad(a, b, c, d);
      }
    }
    return this;
  }

  /** Ellipsoid centered at (x,y,z). */
  sphere(rx: number, ry: number, rz: number, x = 0, y = 0, z = 0, seg = 10, rings = 7): this {
    const prof: P2[] = [];
    for (let i = 0; i <= rings; i++) {
      const a = -Math.PI / 2 + (Math.PI * i) / rings;
      prof.push([Math.cos(a) * rx, Math.sin(a) * ry]);
    }
    prof[0][0] = 0;
    prof[rings][0] = 0;
    return this.at(x, y, z, () => this.lathe(prof, seg, { sz: rz / rx, smooth: 89 }));
  }

  /** Cylinder along an axis, centered at (x,y,z). */
  cyl(r: number, len: number, axis: "x" | "y" | "z", x = 0, y = 0, z = 0, seg = 12, r2 = r): this {
    const rot = axis === "x" ? place(x, y, z, 0, 0, Math.PI / 2) : axis === "z" ? place(x, y, z, Math.PI / 2, 0, 0) : place(x, y, z);
    return this.with(rot, () =>
      this.lathe([[0, -len / 2], [r, -len / 2], [r2, len / 2], [0, len / 2]], seg, { smooth: 30 }),
    );
  }

  /** Box spanning from point a to point b with the given cross-section. */
  strut(a: P3, b: P3, w: number, h: number): this {
    const dir = new Vector3(b[0] - a[0], b[1] - a[1], b[2] - a[2]);
    const len = dir.length();
    if (len < 1e-6) return this;
    dir.scaleInPlace(1 / len);
    let xAxis = Vector3.Cross(Vector3.Up(), dir);
    if (xAxis.lengthSquared() < 1e-6) xAxis = new Vector3(1, 0, 0);
    xAxis.normalize();
    const yAxis = Vector3.Cross(dir, xAxis).normalize();
    const m = Matrix.FromValues(
      xAxis.x, xAxis.y, xAxis.z, 0,
      yAxis.x, yAxis.y, yAxis.z, 0,
      dir.x, dir.y, dir.z, 0,
      (a[0] + b[0]) / 2, (a[1] + b[1]) / 2, (a[2] + b[2]) / 2, 1,
    );
    return this.with(m, () => this.box(w, h, len));
  }

  /** Torus segment in the (y,z) plane around the x axis (for hose reels etc.). */
  torus(R: number, r: number, x = 0, y = 0, z = 0, seg = 16, tube = 6): this {
    const prof: P2[] = [];
    for (let i = 0; i <= tube; i++) {
      const a = -Math.PI / 2 + (Math.PI * 2 * i) / tube;
      prof.push([R + Math.cos(a) * r, Math.sin(a) * r]);
    }
    return this.with(place(x, y, z, 0, 0, Math.PI / 2), () => this.lathe(prof, seg, { smooth: 70 }));
  }

  get empty() {
    return this.idx.length === 0;
  }

  toMesh(name: string, scene: Scene): Mesh {
    const vd = new VertexData();
    vd.positions = this.pos;
    vd.normals = this.nrm;
    vd.colors = this.col;
    vd.indices = this.idx;
    const mesh = new Mesh(name, scene);
    vd.applyToMesh(mesh, false);
    return mesh;
  }
}
