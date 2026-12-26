// Procedural meshes for ambient life: dogs, birds, ducks, boats, sky traffic, buses and bus stops.
import { Color3, Color4, Mesh, MeshBuilder, StandardMaterial, TransformNode, VertexBuffer, type InstancedMesh, type Scene } from "@babylonjs/core";

const hexColor = (h: string) => Color3.FromHexString(h);

/** Paints a mesh with a flat vertex colour (so merged meshes can keep several colours with one material). */
function paint(m: Mesh, hex: string): Mesh {
  const c = hexColor(hex);
  const n = m.getTotalVertices();
  const cols = new Float32Array(n * 4);
  for (let i = 0; i < n; i++) {
    cols[i * 4] = c.r;
    cols[i * 4 + 1] = c.g;
    cols[i * 4 + 2] = c.b;
    cols[i * 4 + 3] = 1;
  }
  m.setVerticesData(VertexBuffer.ColorKind, cols);
  return m;
}

function box(scene: Scene, w: number, h: number, d: number, x: number, y: number, z: number, hex: string): Mesh {
  const m = MeshBuilder.CreateBox("amb-part", { width: w, height: h, depth: d }, scene);
  m.position.set(x, y, z);
  m.bakeCurrentTransformIntoVertices();
  return paint(m, hex);
}

function merge(name: string, parts: Mesh[], mat: StandardMaterial): Mesh {
  const m = Mesh.MergeMeshes(parts, true, true)!;
  m.name = name;
  m.material = mat;
  m.isPickable = false;
  return m;
}

let sharedMat: StandardMaterial | null = null;
let sharedMatTwoSided: StandardMaterial | null = null;
function vcMat(scene: Scene, twoSided = false): StandardMaterial {
  if (twoSided) {
    if (!sharedMatTwoSided || sharedMatTwoSided.getScene() !== scene) {
      sharedMatTwoSided = new StandardMaterial("amb-vc2", scene);
      sharedMatTwoSided.diffuseColor = Color3.White();
      sharedMatTwoSided.specularColor = new Color3(0.05, 0.05, 0.05);
      sharedMatTwoSided.backFaceCulling = false;
    }
    return sharedMatTwoSided;
  }
  if (!sharedMat || sharedMat.getScene() !== scene) {
    sharedMat = new StandardMaterial("amb-vc", scene);
    sharedMat.diffuseColor = Color3.White();
    sharedMat.specularColor = new Color3(0.08, 0.08, 0.08);
  }
  return sharedMat;
}

// ---------------------------------------------------------------- thin instance helpers

/** Writes a yaw/scale/translation matrix (Babylon row-major layout) into `buf` at `o`. */
export function writeTRS(buf: Float32Array, o: number, x: number, y: number, z: number, yaw: number, sx: number, sy: number, sz: number) {
  const c = Math.cos(yaw);
  const s = Math.sin(yaw);
  buf[o] = c * sx;
  buf[o + 1] = 0;
  buf[o + 2] = -s * sx;
  buf[o + 3] = 0;
  buf[o + 4] = 0;
  buf[o + 5] = sy;
  buf[o + 6] = 0;
  buf[o + 7] = 0;
  buf[o + 8] = s * sz;
  buf[o + 9] = 0;
  buf[o + 10] = c * sz;
  buf[o + 11] = 0;
  buf[o + 12] = x;
  buf[o + 13] = y;
  buf[o + 14] = z;
  buf[o + 15] = 1;
}

/** A mesh drawn as a fixed-capacity pool of thin instances. */
export class ThinPool {
  readonly buf: Float32Array;
  count = 0;
  constructor(
    readonly mesh: Mesh,
    readonly capacity: number,
  ) {
    this.buf = new Float32Array(capacity * 16);
    mesh.thinInstanceSetBuffer("matrix", this.buf, 16, false);
    mesh.thinInstanceCount = 0;
    mesh.alwaysSelectAsActiveMesh = true;
    mesh.doNotSyncBoundingInfo = true;
  }
  begin() {
    this.count = 0;
  }
  push(x: number, y: number, z: number, yaw: number, sx = 1, sy = 1, sz = 1) {
    if (this.count >= this.capacity) return;
    writeTRS(this.buf, this.count * 16, x, y, z, yaw, sx, sy, sz);
    this.count++;
  }
  end() {
    this.mesh.thinInstanceCount = this.count;
    this.mesh.thinInstanceBufferUpdated("matrix");
    this.mesh.setEnabled(this.count > 0);
  }
}

// ---------------------------------------------------------------- birds, ducks

export function birdMeshes(scene: Scene, bodyHex: string, wingHex: string, size: number) {
  const s = size;
  const body = MeshBuilder.CreateSphere("bird-body", { diameter: 0.2 * s, segments: 5 }, scene);
  body.scaling.set(0.9, 0.85, 1.6);
  body.bakeCurrentTransformIntoVertices();
  paint(body, bodyHex);
  const head = MeshBuilder.CreateSphere("bird-head", { diameter: 0.12 * s, segments: 4 }, scene);
  head.position.set(0, 0.07 * s, 0.15 * s);
  head.bakeCurrentTransformIntoVertices();
  paint(head, bodyHex);
  const beak = box(scene, 0.03 * s, 0.03 * s, 0.07 * s, 0, 0.06 * s, 0.23 * s, "#f0b030");
  const bodies = merge("birds", [body, head, beak], vcMat(scene));
  // V-shaped wings: tips raised; flapping = scaling Y between +1 and -1.
  const wing = new Mesh("bird-wings", scene);
  const w = 0.34 * s;
  const d = 0.1 * s;
  const tip = 0.09 * s;
  const positions = [0, 0, -d, 0, 0, d, -w, tip, 0, 0, 0, -d, w, tip, 0, 0, 0, d];
  const indices = [0, 1, 2, 3, 5, 4];
  const normals = [0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0];
  wing.setVerticesData(VertexBuffer.PositionKind, positions);
  wing.setVerticesData(VertexBuffer.NormalKind, normals);
  wing.setIndices(indices);
  paint(wing, wingHex);
  wing.material = vcMat(scene, true);
  wing.isPickable = false;
  return { bodies, wings: wing };
}

export function duckMesh(scene: Scene): Mesh {
  const body = MeshBuilder.CreateSphere("duck-body", { diameter: 0.42, segments: 6 }, scene);
  body.scaling.set(0.8, 0.6, 1.25);
  body.position.y = 0.08;
  body.bakeCurrentTransformIntoVertices();
  paint(body, "#8a6a48");
  const head = MeshBuilder.CreateSphere("duck-head", { diameter: 0.2, segments: 5 }, scene);
  head.position.set(0, 0.28, 0.2);
  head.bakeCurrentTransformIntoVertices();
  paint(head, "#2f7a3a");
  const ring = box(scene, 0.13, 0.03, 0.12, 0, 0.19, 0.18, "#f4f4f4");
  const beak = box(scene, 0.08, 0.04, 0.12, 0, 0.26, 0.33, "#f2a71b");
  const tail = box(scene, 0.12, 0.06, 0.1, 0, 0.17, -0.27, "#3c3028");
  return merge("ducks", [body, head, ring, beak, tail], vcMat(scene));
}

// ---------------------------------------------------------------- boats & sky

export function sailboatMesh(scene: Scene, hullHex: string, sailHex: string): Mesh {
  const hull = MeshBuilder.CreateCylinder("hull", { diameterTop: 2.4, diameterBottom: 1.2, height: 1.0, tessellation: 10 }, scene);
  hull.scaling.set(1, 1, 3.2);
  hull.position.y = 0.3;
  hull.bakeCurrentTransformIntoVertices();
  paint(hull, hullHex);
  const deck = box(scene, 1.6, 0.1, 5.5, 0, 0.82, 0, "#c99a5e");
  const mast = box(scene, 0.12, 6.5, 0.12, 0, 4.0, 0.5, "#eeeeee");
  const sail = MeshBuilder.CreateCylinder("sail", { diameterTop: 0, diameterBottom: 3.4, height: 5.6, tessellation: 3 }, scene);
  sail.scaling.set(0.06, 1, 1);
  sail.position.set(0, 3.9, -0.6);
  sail.bakeCurrentTransformIntoVertices();
  paint(sail, sailHex);
  return merge("sailboat", [hull, deck, mast, sail], vcMat(scene));
}

export function motorboatMesh(scene: Scene, hullHex: string): Mesh {
  const hull = MeshBuilder.CreateCylinder("mhull", { diameterTop: 2.6, diameterBottom: 1.4, height: 1.1, tessellation: 10 }, scene);
  hull.scaling.set(1, 1, 3.0);
  hull.position.y = 0.3;
  hull.bakeCurrentTransformIntoVertices();
  paint(hull, hullHex);
  const cabin = box(scene, 1.8, 1.2, 2.2, 0, 1.4, -0.6, "#f4f4f4");
  const glass = box(scene, 1.85, 0.5, 1.6, 0, 1.65, -0.4, "#3a5a78");
  const stripe = box(scene, 2.62, 0.18, 4.6, 0, 0.62, 0, "#f2c230");
  return merge("motorboat", [hull, cabin, glass, stripe], vcMat(scene));
}

export function planeMesh(scene: Scene): Mesh {
  const body = MeshBuilder.CreateCylinder("pbody", { diameter: 1.6, height: 11, tessellation: 10 }, scene);
  body.rotation.x = Math.PI / 2;
  body.bakeCurrentTransformIntoVertices();
  paint(body, "#f4f6f8");
  const nose = MeshBuilder.CreateSphere("pnose", { diameter: 1.6, segments: 6 }, scene);
  nose.position.z = 5.5;
  nose.bakeCurrentTransformIntoVertices();
  paint(nose, "#f4f6f8");
  const wing = box(scene, 14, 0.18, 2.0, 0, -0.2, 0.6, "#3d7fd1");
  const tailWing = box(scene, 5, 0.14, 1.2, 0, 0.2, -5, "#3d7fd1");
  const fin = box(scene, 0.15, 2.2, 1.6, 0, 1.3, -5, "#ff6a3d");
  return merge("plane", [body, nose, wing, tailWing, fin], vcMat(scene));
}

export function balloonMesh(scene: Scene, colors: string[]): Mesh {
  const parts: Mesh[] = [];
  const n = colors.length;
  for (let i = 0; i < n; i++) {
    const s = MeshBuilder.CreateSphere("bal", { diameter: 12, segments: 10, arc: 1 / n }, scene);
    s.rotation.y = (i / n) * Math.PI * 2;
    s.scaling.y = 1.2;
    s.position.y = 12;
    s.bakeCurrentTransformIntoVertices();
    parts.push(paint(s, colors[i]));
  }
  parts.push(box(scene, 2, 1.4, 2, 0, 3.2, 0, "#8a5a33"));
  for (const [x, z] of [[-0.9, -0.9], [0.9, -0.9], [-0.9, 0.9], [0.9, 0.9]]) parts.push(box(scene, 0.06, 3.6, 0.06, x, 5.6, z, "#4a3a2a"));
  return merge("balloon", parts, vcMat(scene, true));
}

// ---------------------------------------------------------------- bus & bus stops

export const BUS_SPEC = { length: 9.6, width: 2.4, height: 3.0, wheelBase: 5.2, wheelX: 1.08, wheelRadius: 0.5 };

let busTpl: Mesh | null = null;
/** Instance of a city bus shell (wheels come from the underlying vehicle). */
export function busShell(scene: Scene, color: string): InstancedMesh {
  if (!busTpl || busTpl.getScene() !== scene) {
    const L = BUS_SPEC.length;
    const W = BUS_SPEC.width;
    const parts = [
      box(scene, W, 2.1, L, 0, 1.55, 0, "#ffffff"),
      box(scene, W + 0.04, 0.9, L - 2.6, 0, 2.05, -0.4, "#2c3d52"),
      box(scene, W - 0.3, 1.0, 0.06, 0, 2.0, L / 2 + 0.01, "#2c3d52"),
      box(scene, W + 0.02, 0.12, L + 0.02, 0, 2.62, 0, "#e8e8e8"),
      box(scene, W - 0.4, 0.3, L * 0.5, 0, 2.75, -0.5, "#d0d4d8"),
      box(scene, 0.5, 0.18, 0.06, -0.75, 0.85, L / 2 + 0.02, "#fff6c8"),
      box(scene, 0.5, 0.18, 0.06, 0.75, 0.85, L / 2 + 0.02, "#fff6c8"),
      box(scene, 0.5, 0.18, 0.06, -0.75, 0.9, -L / 2 - 0.02, "#d01a1a"),
      box(scene, 0.5, 0.18, 0.06, 0.75, 0.9, -L / 2 - 0.02, "#d01a1a"),
      box(scene, 1.4, 0.32, 0.06, 0, 2.72, L / 2 + 0.02, "#ffb000"),
    ];
    // Door on the right (curb) side.
    parts.push(box(scene, 0.06, 1.9, 1.1, -W / 2 - 0.01, 1.45, L / 2 - 1.6, "#3a4a5e"));
    busTpl = merge("bus-tpl", parts, vcMat(scene));
    busTpl.registerInstancedBuffer("color", 4);
    busTpl.instancedBuffers.color = new Color4(1, 1, 1, 1);
    busTpl.isVisible = false;
  }
  const inst = busTpl.createInstance("bus");
  const c = hexColor(color);
  inst.instancedBuffers.color = new Color4(c.r, c.g, c.b, 1);
  inst.isPickable = false;
  return inst;
}

export function busStopMesh(scene: Scene): Mesh {
  const parts = [
    box(scene, 0.1, 2.6, 0.1, 0, 1.3, 0, "#7d858c"),
    box(scene, 0.08, 0.6, 0.6, 0, 2.45, 0, "#1f6fd1"),
    box(scene, 0.1, 0.16, 0.4, 0, 2.45, 0, "#ffffff"),
  ];
  return merge("bus-stops", parts, vcMat(scene));
}

// ---------------------------------------------------------------- dogs

const DOG_COLORS = ["#c48a4a", "#3a2a1e", "#e8d8b8", "#8a6a4a", "#f2f2f2", "#d9a35a"];

export class DogFactory {
  readonly body: Mesh;
  readonly leg: Mesh;
  readonly tail: Mesh;
  readonly leash: Mesh;
  constructor(scene: Scene) {
    const mat = new StandardMaterial("dog-mat", scene);
    mat.diffuseColor = Color3.White();
    mat.specularColor = new Color3(0.05, 0.05, 0.05);
    const torso = MeshBuilder.CreateBox("dt", { width: 0.26, height: 0.24, depth: 0.62 }, scene);
    torso.position.y = 0.4;
    torso.bakeCurrentTransformIntoVertices();
    const head = MeshBuilder.CreateBox("dh", { width: 0.22, height: 0.22, depth: 0.24 }, scene);
    head.position.set(0, 0.58, 0.36);
    head.bakeCurrentTransformIntoVertices();
    const snout = MeshBuilder.CreateBox("ds", { width: 0.12, height: 0.1, depth: 0.14 }, scene);
    snout.position.set(0, 0.53, 0.53);
    snout.bakeCurrentTransformIntoVertices();
    const earL = MeshBuilder.CreateBox("de", { width: 0.06, height: 0.14, depth: 0.08 }, scene);
    earL.position.set(-0.1, 0.66, 0.33);
    earL.bakeCurrentTransformIntoVertices();
    const earR = earL.clone("de2");
    earR.position.x = 0.2;
    earR.bakeCurrentTransformIntoVertices();
    this.body = Mesh.MergeMeshes([torso, head, snout, earL, earR], true, true)!;
    this.body.name = "dog-body";
    this.leg = MeshBuilder.CreateBox("dog-leg", { width: 0.08, height: 0.3, depth: 0.08 }, scene);
    this.leg.position.y = -0.15;
    this.leg.bakeCurrentTransformIntoVertices();
    this.tail = MeshBuilder.CreateBox("dog-tail", { width: 0.05, height: 0.05, depth: 0.26 }, scene);
    this.tail.position.z = -0.13;
    this.tail.bakeCurrentTransformIntoVertices();
    this.leash = MeshBuilder.CreateBox("dog-leash", { width: 0.025, height: 0.025, depth: 1 }, scene);
    this.leash.position.z = 0.5;
    this.leash.bakeCurrentTransformIntoVertices();
    for (const t of [this.body, this.leg, this.tail, this.leash]) {
      t.material = mat;
      t.registerInstancedBuffer("color", 4);
      t.instancedBuffers.color = new Color4(1, 1, 1, 1);
      t.isVisible = false;
      t.isPickable = false;
    }
  }
}

/** A small procedurally animated dog on a leash. */
export class Dog {
  readonly root: TransformNode;
  private legs: InstancedMesh[] = [];
  private tail: InstancedMesh;
  private leash: InstancedMesh;
  private parts: InstancedMesh[] = [];
  x = 0;
  z = 0;
  heading = 0;
  speed = 0;
  private phase = Math.random() * 6;
  private t = Math.random() * 6;

  constructor(scene: Scene, f: DogFactory, colorIndex: number, readonly scale: number) {
    this.root = new TransformNode("dog", scene);
    this.root.scaling.setAll(scale);
    const c = hexColor(DOG_COLORS[colorIndex % DOG_COLORS.length]);
    const col = new Color4(c.r, c.g, c.b, 1);
    const inst = (tpl: Mesh, parent: TransformNode | null) => {
      const i = tpl.createInstance("dogp");
      i.parent = parent;
      i.isPickable = false;
      i.instancedBuffers.color = col;
      this.parts.push(i);
      return i;
    };
    inst(f.body, this.root);
    for (const [x, z] of [[-0.09, 0.22], [0.09, 0.22], [-0.09, -0.22], [0.09, -0.22]]) {
      const l = inst(f.leg, this.root);
      l.position.set(x, 0.3, z);
      this.legs.push(l);
    }
    this.tail = inst(f.tail, this.root);
    this.tail.position.set(0, 0.48, -0.3);
    this.tail.rotation.x = -0.6;
    this.leash = inst(f.leash, null);
    this.leash.instancedBuffers.color = new Color4(0.85, 0.15, 0.15, 1);
  }

  /** Updates visuals; (hx, hy, hz) is the owner's hand. */
  sync(dt: number, y: number, hx: number, hy: number, hz: number, leashed: boolean) {
    this.t += dt;
    this.root.position.set(this.x, y, this.z);
    this.root.rotation.y = this.heading;
    const moving = this.speed > 0.2;
    this.phase += dt * (4 + this.speed * 5);
    const sw = moving ? Math.sin(this.phase) * 0.6 : 0;
    this.legs[0].rotation.x = sw;
    this.legs[3].rotation.x = sw;
    this.legs[1].rotation.x = -sw;
    this.legs[2].rotation.x = -sw;
    this.tail.rotation.y = Math.sin(this.t * (moving ? 9 : 14)) * 0.5;
    this.leash.setEnabled(leashed);
    if (leashed) {
      const cx = this.x + Math.sin(this.heading) * 0.36 * this.scale;
      const cy = y + 0.58 * this.scale;
      const cz = this.z + Math.cos(this.heading) * 0.36 * this.scale;
      const dx = cx - hx;
      const dy = cy - hy;
      const dz = cz - hz;
      const len = Math.hypot(dx, dy, dz) || 0.01;
      this.leash.position.set(hx, hy, hz);
      this.leash.rotation.y = Math.atan2(dx, dz);
      this.leash.rotation.x = -Math.asin(Math.max(-1, Math.min(1, dy / len)));
      this.leash.scaling.set(1, 1, len);
    }
  }

  dispose() {
    for (const p of this.parts) p.dispose();
    this.root.dispose();
  }
}
