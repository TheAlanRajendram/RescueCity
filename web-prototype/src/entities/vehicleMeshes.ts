import { Color3, FresnelParameters, Matrix, Mesh, MeshBuilder, StandardMaterial, VertexData, type BaseTexture, type Scene } from "@babylonjs/core";
import { VEHICLE_SPECS, type VehicleModel } from "./vehicleTypes";
import { liveryTexture } from "../world/textures";
import { Geo, grey, rgb, type P2, type P3, type RGB } from "./meshKit";

/** Box whose top face can be narrower/shorter and shifted (for cabins, hoods, windshields). */
export function taperedBox(scene: Scene, name: string, w: number, h: number, d: number, topW: number, topD: number, topZ = 0): Mesh {
  const b = [
    [-w / 2, 0, -d / 2], [w / 2, 0, -d / 2], [w / 2, 0, d / 2], [-w / 2, 0, d / 2],
  ];
  const t = [
    [-topW / 2, h, topZ - topD / 2], [topW / 2, h, topZ - topD / 2], [topW / 2, h, topZ + topD / 2], [-topW / 2, h, topZ + topD / 2],
  ];
  const faces = [
    [b[0], b[1], b[2], b[3]],
    [t[3], t[2], t[1], t[0]],
    [b[3], b[2], t[2], t[3]],
    [b[1], b[0], t[0], t[1]],
    [b[0], b[3], t[3], t[0]],
    [b[2], b[1], t[1], t[2]],
  ];
  const positions: number[] = [];
  const normals: number[] = [];
  const uvs: number[] = [];
  const indices: number[] = [];
  const center = [0, h / 2, 0];
  for (const f of faces) {
    const base = positions.length / 3;
    const e1 = f[1].map((v, i) => v - f[0][i]);
    const e2 = f[2].map((v, i) => v - f[0][i]);
    let n = [e1[1] * e2[2] - e1[2] * e2[1], e1[2] * e2[0] - e1[0] * e2[2], e1[0] * e2[1] - e1[1] * e2[0]];
    const len = Math.hypot(n[0], n[1], n[2]) || 1;
    n = n.map((v) => v / len);
    const fc = [0, 1, 2].map((i) => (f[0][i] + f[1][i] + f[2][i] + f[3][i]) / 4 - center[i]);
    if (n[0] * fc[0] + n[1] * fc[1] + n[2] * fc[2] < 0) n = n.map((v) => -v);
    f.forEach((p, k) => {
      positions.push(...p);
      normals.push(...n);
      uvs.push(k === 1 || k === 2 ? 1 : 0, k >= 2 ? 1 : 0);
    });
    indices.push(base, base + 1, base + 2, base, base + 2, base + 3);
  }
  const vd = new VertexData();
  vd.positions = positions;
  vd.normals = normals;
  vd.uvs = uvs;
  vd.indices = indices;
  const mesh = new Mesh(name, scene);
  vd.applyToMesh(mesh);
  return mesh;
}

export interface WheelSlot {
  x: number;
  z: number;
  front: boolean;
}

export interface VehicleTemplates {
  /** Painted shell (vertex colors x per-instance "color"). */
  body: Mesh;
  glass: Mesh;
  /** Trim, chrome, grille, plates, undercarriage (vertex colored). */
  detail: Mesh;
  /** Unlit lamp lenses (head/tail/indicator/beacon lenses). */
  lamps: Mesh;
  /** Bright overlays enabled while braking / reversing. */
  brake?: Mesh;
  reverse?: Mesh;
  decal?: Mesh;
  goldDecal?: Mesh;
  lightRed?: Mesh;
  lightBlue?: Mesh;
  ladder?: Mesh;
  wheelRadius: number;
  wheelX: number;
  wheels: WheelSlot[];
  lightbarY: number;
  civilian: boolean;
  /** Fixed paint (e.g. taxi yellow) overriding the requested color. */
  fixedColor?: string;
}

const C = {
  black: grey(0.03),
  dark: grey(0.07),
  trim: grey(0.12),
  grille: grey(0.05),
  rubber: grey(0.045),
  steel: grey(0.35),
  silver: grey(0.62),
  chrome: grey(0.9),
  plate: rgb("#f3f0e2"),
  plateY: rgb("#f2c230"),
  head: [1, 0.97, 0.86] as RGB,
  tail: [0.42, 0.015, 0.025] as RGB,
  amber: [1, 0.5, 0.05] as RGB,
  revDim: grey(0.55),
  redLens: [0.5, 0.05, 0.06] as RGB,
  blueLens: [0.07, 0.14, 0.55] as RGB,
  white: grey(1),
};

const SERVICE_PAINT: Partial<Record<VehicleModel, string>> = {
  police: "#f4f6f8",
  fire: "#c81e1e",
  ambulance: "#f5f6f2",
};

interface Groups {
  body: Geo;
  glass: Geo;
  detail: Geo;
  lamps: Geo;
  brake: Geo;
  reverse: Geo;
  red: Geo;
  blue: Geo;
}

interface Arch {
  zc: number;
  ra: number;
  yc: number;
  /** Flat-topped length for tandem axles. */
  span?: number;
}

/** Bottom edge (rear to front) with semicircular wheel arch notches. */
function archedBottom(yb: number, arches: Arch[], steps = 9): P2[] {
  const pts: P2[] = [];
  for (const a of [...arches].sort((p, q) => p.zc - q.zc)) {
    const d = a.yc - yb;
    if (Math.abs(d) >= a.ra) continue;
    const beta = Math.asin(d / a.ra);
    const a0 = Math.PI + beta;
    const a1 = -beta;
    const half = (a.span ?? 0) / 2;
    for (let k = 0; k <= steps; k++) {
      const t = a0 + ((a1 - a0) * k) / steps;
      const zc = t > Math.PI / 2 ? a.zc - half : a.zc + half;
      if (half > 0 && k > 0 && (a0 + ((a1 - a0) * (k - 1)) / steps > Math.PI / 2) !== t > Math.PI / 2) {
        pts.push([a.zc - half, a.yc + a.ra], [a.zc + half, a.yc + a.ra]);
      }
      pts.push([zc + Math.cos(t) * a.ra, a.yc + Math.sin(t) * a.ra]);
    }
  }
  return pts;
}

/** Sedan-like shape parameters (front is +z). */
interface CarShape {
  r: number;
  yb: number;
  noseY: number;
  cowlZ: number;
  beltY: number;
  deckZ: number;
  deckY: number;
  tailY: number;
  wsZ: number;
  roofFZ: number;
  roofRZ: number;
  rwZ: number;
  roofY: number;
  tumble: number;
  cPillar: number;
}

/** Creates and caches template meshes per vehicle model; vehicles are built from instances. */
export class VehicleMeshFactory {
  private cache = new Map<VehicleModel, VehicleTemplates>();
  readonly wheel: Mesh;
  private mats: Record<string, StandardMaterial> = {};
  readonly allTemplates: Mesh[] = [];
  private envTex: BaseTexture | null = null;

  constructor(private scene: Scene) {
    const m = (name: string, diffuse: string, spec: number, power: number, emissive?: string) => {
      const mm = new StandardMaterial(`veh-${name}`, scene);
      mm.diffuseColor = Color3.FromHexString(diffuse);
      mm.specularColor = new Color3(spec, spec, spec);
      mm.specularPower = power;
      if (emissive) mm.emissiveColor = Color3.FromHexString(emissive);
      this.mats[name] = mm;
      return mm;
    };
    m("paint", "#ffffff", 0.85, 140);
    m("glass", "#2a3a4c", 1.0, 180, "#060b12");
    m("detail", "#ffffff", 0.35, 48);
    const lamps = m("lamps", "#ffffff", 0, 1);
    lamps.disableLighting = true;
    const unlit = (name: string, color: string) => {
      const u = m(name, "#000000", 0, 1, color);
      u.disableLighting = true;
      return u;
    };
    unlit("brake", "#ff1a1a");
    unlit("reverse", "#f4f6ff");
    unlit("red", "#ff1414");
    unlit("blue", "#2a5bff");

    // Wheel: unit diameter, tyre width 0.34 (uniformly scaled per vehicle so spokes stay round).
    const w = new Geo();
    const hw = 0.17;
    w.with(Matrix.RotationZ(Math.PI / 2), () => {
      w.c(C.rubber).lathe([[0.36, -hw], [0.44, -hw - 0.005], [0.49, -hw + 0.035], [0.5, -hw + 0.07], [0.5, hw - 0.07], [0.49, hw - 0.035], [0.44, hw + 0.005], [0.36, hw]], 20, { smooth: 50 });
      w.c(C.steel).lathe([[0.355, hw - 0.005], [0.355, -hw + 0.005]], 16);
    });
    for (const s of [-1, 1]) {
      const fx = s * (hw - 0.03);
      w.c(grey(0.16)).cyl(0.35, 0.02, "x", fx, 0, 0, 16);
      w.c(C.chrome).torus(0.345, 0.022, s * (hw - 0.01), 0, 0, 18, 5);
      w.c(grey(0.78));
      for (let k = 0; k < 5; k++) {
        const a = (k / 5) * Math.PI * 2;
        w.at(s * (hw - 0.012), 0, 0, () => w.box(0.03, 0.075, 0.3, 0, 0, 0.18, 0.01), a, 0, 0);
      }
      w.c(C.chrome).cyl(0.085, 0.04, "x", s * (hw - 0.005), 0, 0, 12, 0.065);
    }
    this.wheel = w.toMesh("wheel", scene);
    this.wheel.material = this.mats.detail;
    this.hide(this.wheel);

    // Glossy reflections when the world provides an environment texture.
    let tick = 0;
    scene.onBeforeRenderObservable.add(() => {
      if (tick++ % 60 === 0) this.syncEnvironment();
    });
  }

  /** Uses scene.environmentTexture (if any) for fresnel reflections on paint and glass. */
  private syncEnvironment() {
    const env = this.scene.environmentTexture;
    if (env === this.envTex) return;
    this.envTex = env;
    const apply = (mat: StandardMaterial, edge: number, face: number) => {
      mat.reflectionTexture = env && env.isCube ? env : null;
      if (mat.reflectionTexture) {
        mat.reflectionFresnelParameters = new FresnelParameters({ leftColor: new Color3(edge, edge, edge), rightColor: new Color3(face, face, face), bias: 0.05, power: 2.2 });
      }
    };
    apply(this.mats.paint, 0.55, 0.06);
    apply(this.mats.glass, 0.9, 0.18);
    apply(this.mats.detail, 0.3, 0.04);
  }

  private hide(mesh: Mesh) {
    mesh.isVisible = false;
    mesh.isPickable = false;
    this.allTemplates.push(mesh);
  }

  get(model: VehicleModel): VehicleTemplates {
    let t = this.cache.get(model);
    if (!t) {
      t = this.build(model);
      this.cache.set(model, t);
    }
    return t;
  }

  private toMesh(name: string, g: Geo, mat: StandardMaterial): Mesh | undefined {
    if (g.empty) return undefined;
    const mesh = g.toMesh(name, this.scene);
    mesh.material = mat;
    this.hide(mesh);
    return mesh;
  }

  private build(model: VehicleModel): VehicleTemplates {
    const s = VEHICLE_SPECS[model];
    const W = s.width;
    const L = s.length;
    const g: Groups = {
      body: new Geo(), glass: new Geo(), detail: new Geo(), lamps: new Geo(),
      brake: new Geo(), reverse: new Geo(), red: new Geo(), blue: new Geo(),
    };
    const paint = SERVICE_PAINT[model] ? rgb(SERVICE_PAINT[model]!) : C.white;
    g.body.c(paint);
    const wb = s.wheelBase / 2;
    let r = 0.34;
    let lightbarY = 0;
    let decal: Mesh | undefined;
    let goldDecal: Mesh | undefined;
    let ladder: Mesh | undefined;
    let fixedColor: string | undefined;
    const wheels: WheelSlot[] = [];
    let wheelX = W / 2 - 0.17;

    const car = (sh: CarShape) => {
      r = sh.r;
      this.carBody(g, W, L, wb, sh, paint);
      wheelX = W / 2 - 0.15;
      return sh;
    };

    switch (model) {
      case "sedan":
      case "taxi": {
        const sh = car({ r: 0.34, yb: 0.3, noseY: 0.76, cowlZ: 0.95, beltY: 0.95, deckZ: -1.3, deckY: 0.98, tailY: 0.96, wsZ: 0.92, roofFZ: 0.12, roofRZ: -0.78, rwZ: -1.32, roofY: 1.42, tumble: 0.2, cPillar: 0.16 });
        if (model === "taxi") {
          fixedColor = "#f2b705";
          // Roof sign and checker stripe.
          g.detail.c(C.dark).box(0.5, 0.05, 0.22, 0, sh.roofY + 0.045, -0.3, 0.02);
          g.lamps.c([1, 0.88, 0.45]).box(0.46, 0.13, 0.18, 0, sh.roofY + 0.13, -0.3, 0.03);
          for (const side of [-1, 1]) {
            for (let k = 0; k < 14; k++) {
              for (let row = 0; row < 2; row++) {
                g.detail.c((k + row) % 2 ? C.white : C.black).box(0.012, 0.055, 0.12, side * (W / 2 + 0.004), 0.72 - row * 0.055, -0.8 + k * 0.12);
              }
            }
          }
        }
        break;
      }
      case "police": {
        const sh = car({ r: 0.35, yb: 0.3, noseY: 0.77, cowlZ: 1.0, beltY: 0.96, deckZ: -1.42, deckY: 0.99, tailY: 0.97, wsZ: 0.98, roofFZ: 0.16, roofRZ: -0.84, rwZ: -1.4, roofY: 1.44, tumble: 0.2, cPillar: 0.16 });
        // Push bar.
        g.detail.c(C.black);
        for (const side of [-1, 1]) g.detail.box(0.06, 0.42, 0.06, side * 0.42, 0.6, L / 2 + 0.12, 0.015);
        g.detail.box(0.98, 0.06, 0.06, 0, 0.78, L / 2 + 0.12, 0.015);
        g.detail.box(0.98, 0.06, 0.06, 0, 0.5, L / 2 + 0.12, 0.015);
        g.detail.box(0.9, 0.04, 0.2, 0, 0.42, L / 2 + 0.04);
        // Grille flashers.
        g.lamps.c(C.redLens).box(0.1, 0.05, 0.03, -0.24, 0.68, L / 2 + 0.005);
        g.lamps.c(C.blueLens).box(0.1, 0.05, 0.03, 0.24, 0.68, L / 2 + 0.005);
        g.red.box(0.11, 0.06, 0.03, -0.24, 0.68, L / 2 + 0.01);
        g.blue.box(0.11, 0.06, 0.03, 0.24, 0.68, L / 2 + 0.01);
        // Lightbar on a roof rack.
        lightbarY = sh.roofY + 0.03;
        this.lightbar(g, 1.3, lightbarY, -0.3, 3);
        // Antenna and spotlight.
        g.detail.c(C.black).strut([0.35, sh.roofY, -0.7], [0.38, sh.roofY + 0.55, -0.78], 0.012, 0.012);
        g.detail.c(C.chrome).cyl(0.06, 0.1, "z", -(W / 2 - 0.05), sh.beltY + 0.1, sh.wsZ - 0.08, 10);
        g.lamps.c(C.head).cyl(0.05, 0.02, "z", -(W / 2 - 0.05), sh.beltY + 0.1, sh.wsZ - 0.02, 10);
        decal = this.decal("police", W + 0.026, 2 * (s.wheelBase / 2 - 0.43) - 0.08, 0.52, 0.64, 0);
        goldDecal = this.decal("police-gold", W + 0.026, 2 * (s.wheelBase / 2 - 0.43) - 0.08, 0.52, 0.64, 0);
        break;
      }
      case "hatch": {
        car({ r: 0.33, yb: 0.3, noseY: 0.78, cowlZ: 0.75, beltY: 0.98, deckZ: -1.72, deckY: 0.99, tailY: 0.99, wsZ: 0.73, roofFZ: -0.05, roofRZ: -1.55, rwZ: -1.86, roofY: 1.48, tumble: 0.18, cPillar: 0.2 });
        // Roof spoiler.
        g.body.box(W - 0.5, 0.04, 0.18, 0, 1.49, -1.62, 0.015);
        break;
      }
      case "suv": {
        const sh = car({ r: 0.4, yb: 0.42, noseY: 0.98, cowlZ: 0.9, beltY: 1.17, deckZ: -2.2, deckY: 1.18, tailY: 1.18, wsZ: 0.88, roofFZ: 0.0, roofRZ: -2.0, rwZ: -2.26, roofY: 1.8, tumble: 0.14, cPillar: 0.18 });
        // Roof rails + skid plates + spare wheel.
        g.detail.c(C.silver);
        for (const side of [-1, 1]) {
          g.detail.box(0.05, 0.05, 1.8, side * (W / 2 - 0.32), sh.roofY + 0.07, -1.0, 0.015);
          for (const z of [-0.2, -1.8]) g.detail.box(0.05, 0.07, 0.06, side * (W / 2 - 0.32), sh.roofY + 0.03, z);
        }
        g.detail.c(C.silver).box(0.9, 0.06, 0.3, 0, sh.yb + 0.04, L / 2 - 0.1, 0.02);
        g.detail.c(C.rubber).cyl(0.3, 0.2, "z", 0, 0.88, -L / 2 - 0.08, 16);
        g.detail.c(C.silver).cyl(0.16, 0.22, "z", 0, 0.88, -L / 2 - 0.09, 10);
        break;
      }
      case "pickup":
        r = 0.4;
        this.pickup(g, W, L, wb, r, paint);
        wheelX = W / 2 - 0.16;
        break;
      case "van":
        r = 0.38;
        this.van(g, W, L, wb, r, paint);
        wheelX = W / 2 - 0.16;
        break;
      case "ambulance": {
        r = 0.42;
        const box = this.ambulance(g, W, L, wb, r, paint);
        wheelX = W / 2 - 0.18;
        lightbarY = 2.03;
        decal = this.decal("ambulance", box.w + 0.024, box.len - 0.3, 1.7, 1.55, box.zc);
        goldDecal = this.decal("ambulance-gold", box.w + 0.024, box.len - 0.3, 1.7, 1.55, box.zc);
        break;
      }
      case "fire": {
        r = 0.55;
        this.fireTruck(g, W, L, wb, r, paint);
        wheelX = W / 2 - 0.24;
        lightbarY = 2.62;
        decal = this.decal("fire", W + 0.024, 5.6, 1.0, 2.0, -1.35);
        goldDecal = this.decal("fire-gold", W + 0.024, 5.6, 1.0, 2.0, -1.35);
        ladder = this.ladder();
        wheels.push({ x: -wheelX, z: -wb - 1.15, front: false }, { x: wheelX, z: -wb - 1.15, front: false });
        break;
      }
    }

    // Undercarriage and arch liners so you can't see through the wheel wells.
    const civilian = !SERVICE_PAINT[model];
    wheels.push({ x: -wheelX, z: wb, front: true }, { x: wheelX, z: wb, front: true }, { x: -wheelX, z: -wb, front: false }, { x: wheelX, z: -wb, front: false });
    g.detail.c(C.black).box(W - 0.3, 0.1, L - 0.7, 0, Math.max(0.22, r * 0.75), 0);
    for (const wl of wheels) {
      if (wl.x > 0) g.detail.box(W - 0.6, r * 1.5, r * 2.1, 0, r + 0.05, wl.z);
    }

    const bodyMesh = this.toMesh(`body-${model}`, g.body, this.mats.paint)!;
    bodyMesh.registerInstancedBuffer("color", 4);
    return {
      body: bodyMesh,
      glass: this.toMesh(`glass-${model}`, g.glass, this.mats.glass)!,
      detail: this.toMesh(`detail-${model}`, g.detail, this.mats.detail)!,
      lamps: this.toMesh(`lamps-${model}`, g.lamps, this.mats.lamps)!,
      brake: this.toMesh(`brake-${model}`, g.brake, this.mats.brake),
      reverse: this.toMesh(`reverse-${model}`, g.reverse, this.mats.reverse),
      lightRed: this.toMesh(`red-${model}`, g.red, this.mats.red),
      lightBlue: this.toMesh(`blue-${model}`, g.blue, this.mats.blue),
      decal,
      goldDecal,
      ladder,
      wheelRadius: r,
      wheelX,
      wheels,
      lightbarY,
      civilian,
      fixedColor,
    };
  }

  // ------------------------------------------------------------------ shared pieces

  /** Rounded sedan/hatch/SUV body with greenhouse, pillars, lights and trim. */
  private carBody(g: Groups, W: number, L: number, wb: number, sh: CarShape, paint: RGB) {
    const zf = L / 2;
    const ra = sh.r + 0.075;
    const yb = sh.yb;
    const prof: P2[] = [
      [zf - 0.18, yb],
      [zf - 0.04, yb + 0.09],
      [zf, yb + 0.24],
      [zf - 0.01, sh.noseY - 0.1],
      [zf - 0.08, sh.noseY - 0.015],
      [zf - 0.22, sh.noseY + 0.02],
      [zf - 0.6, sh.noseY + (sh.beltY - sh.noseY) * 0.45],
      [sh.cowlZ, sh.beltY],
      [sh.deckZ, sh.deckY],
      [-zf + 0.32, sh.deckY - 0.01],
      [-zf + 0.08, sh.tailY - 0.03],
      [-zf, sh.tailY - 0.14],
      [-zf, yb + 0.22],
      [-zf + 0.05, yb + 0.07],
      [-zf + 0.2, yb],
      ...archedBottom(yb, [{ zc: -wb, ra, yc: sh.r }, { zc: wb, ra, yc: sh.r }]),
    ];
    g.body.c(paint).extrude(prof, W / 2, { bevel: 0.075, smooth: 38 });

    // Greenhouse glass, roof and pillars.
    const gw = W / 2 - 0.12;
    const gTop = gw - sh.tumble;
    g.glass.extrude([[sh.wsZ, sh.beltY - 0.05], [sh.roofFZ, sh.roofY - 0.03], [sh.roofRZ, sh.roofY - 0.03], [sh.rwZ, sh.deckY - 0.05]], gw, { bevel: 0.05, tumble: { y0: sh.beltY, y1: sh.roofY, amount: sh.tumble }, smooth: 20 });
    g.body.c(paint).extrude([[sh.roofFZ + 0.09, sh.roofY - 0.05], [sh.roofFZ - 0.02, sh.roofY + 0.025], [sh.roofRZ + 0.03, sh.roofY + 0.025], [sh.roofRZ - 0.1, sh.roofY - 0.05]], gTop + 0.03, { bevel: 0.03 });
    const zB = (sh.roofFZ + sh.roofRZ) / 2 + 0.12;
    g.body.mirrorX(() => {
      g.body.strut([gw + 0.008, sh.beltY - 0.01, sh.wsZ - 0.03], [gTop + 0.02, sh.roofY - 0.01, sh.roofFZ + 0.02], 0.07, 0.07);
      g.body.strut([gw + 0.008, sh.deckY - 0.01, sh.rwZ + 0.05 + sh.cPillar * 0.3], [gTop + 0.02, sh.roofY - 0.01, sh.roofRZ - 0.02 + sh.cPillar * 0.3], 0.06, sh.cPillar);
    });
    g.detail.mirrorX(() => {
      g.detail.c(C.black).strut([gw + 0.012, sh.beltY, zB], [gTop + 0.02, sh.roofY - 0.03, zB - 0.06], 0.02, 0.08);
      g.detail.c(C.chrome).strut([gw + 0.02, sh.beltY + 0.005, sh.wsZ - 0.05], [gw + 0.02, sh.beltY + 0.005, sh.rwZ + 0.08], 0.015, 0.02);
    });
    // Mirrors.
    g.body.mirrorX(() => g.body.box(0.09, 0.1, 0.16, W / 2 + 0.07, sh.beltY + 0.08, sh.wsZ - 0.16, 0.03));
    g.detail.mirrorX(() => g.detail.c(C.black).box(0.1, 0.03, 0.05, W / 2 + 0.01, sh.beltY + 0.04, sh.wsZ - 0.12));
    g.glass.mirrorX(() => g.glass.box(0.07, 0.075, 0.012, W / 2 + 0.075, sh.beltY + 0.08, sh.wsZ - 0.245));
    // Door lines, handles and side skirts.
    const sideX = W / 2 + 0.004;
    g.detail.mirrorX(() => {
      g.detail.c(C.black);
      for (const z of [sh.wsZ + 0.02, zB]) g.detail.box(0.01, sh.beltY - yb - 0.2, 0.012, sideX, (sh.beltY + yb + 0.14) / 2, z);
      g.detail.box(0.01, sh.beltY - sh.r - ra - 0.04, 0.012, sideX, (sh.beltY + sh.r + ra) / 2 - 0.01, Math.max(sh.rwZ + 0.08, -wb + ra * 0.6));
      g.detail.c(C.trim).box(0.05, 0.08, wb * 2 - ra * 2 - 0.1, W / 2 - 0.02, yb + 0.05, 0);
      g.detail.c(C.chrome);
      for (const z of [zB - 0.12, Math.max(sh.rwZ + 0.08, -wb + ra * 0.6) - 0.12]) g.detail.box(0.02, 0.03, 0.13, sideX + 0.008, sh.beltY - 0.12, z);
    });
    // Front: grille, bumper, plate, headlights, indicators.
    g.detail.c(C.chrome).box(W * 0.42, 0.15, 0.04, 0, sh.noseY - 0.16, zf - 0.005, 0.015);
    g.detail.c(C.grille).box(W * 0.42 - 0.05, 0.11, 0.04, 0, sh.noseY - 0.16, zf + 0.003);
    g.detail.c(C.chrome);
    for (let k = 0; k < 2; k++) g.detail.box(W * 0.42 - 0.06, 0.012, 0.01, 0, sh.noseY - 0.18 + k * 0.04, zf + 0.025);
    g.detail.c(C.trim).box(W - 0.12, 0.1, 0.12, 0, yb + 0.1, zf - 0.04, 0.03);
    g.detail.c(C.black).box(W * 0.5, 0.06, 0.04, 0, yb + 0.1, zf + 0.025);
    g.detail.c(C.plate).box(0.46, 0.11, 0.02, 0, yb + 0.24, zf + 0.008, 0.008);
    g.lamps.mirrorX(() => {
      g.lamps.c(C.head).at(W / 2 - 0.3, sh.noseY - 0.07, zf - 0.07, () => g.lamps.box(0.38, 0.11, 0.12, 0, 0, 0, 0.035), 0, 0.22);
      g.lamps.c(C.amber).box(0.09, 0.06, 0.1, W / 2 - 0.06, sh.noseY - 0.1, zf - 0.17, 0.02);
    });
    g.detail.mirrorX(() => g.detail.c(C.chrome).at(W / 2 - 0.3, sh.noseY - 0.07, zf - 0.085, () => g.detail.box(0.4, 0.13, 0.11, 0, 0, 0, 0.03), 0, 0.22));
    // Rear: tail/brake/reverse lights, plate, bumper, exhaust, third brake light.
    const ty = sh.tailY - 0.1;
    for (const side of [-1, 1]) {
      const x = side * (W / 2 - 0.27);
      g.lamps.c(C.tail).box(0.36, 0.12, 0.06, x, ty, -zf + 0.01, 0.025);
      g.brake.box(0.37, 0.13, 0.06, x, ty, -zf + 0.004, 0.025);
      g.lamps.c(C.revDim).box(0.1, 0.06, 0.05, side * (W / 2 - 0.55), ty - 0.02, -zf + 0.005, 0.015);
      g.reverse.box(0.11, 0.065, 0.05, side * (W / 2 - 0.55), ty - 0.02, -zf + 0.0, 0.015);
    }
    g.brake.box(0.34, 0.035, 0.03, 0, sh.roofY - 0.06, sh.roofRZ - 0.12);
    g.detail.c(C.plate).box(0.46, 0.11, 0.02, 0, yb + 0.3, -zf - 0.006, 0.008);
    g.detail.c(C.trim).box(W - 0.12, 0.11, 0.12, 0, yb + 0.1, -zf + 0.04, 0.03);
    g.detail.c(C.chrome).cyl(0.035, 0.14, "z", W / 2 - 0.45, yb + 0.04, -zf + 0.02, 8);
    // Wipers.
    g.detail.c(C.black);
    for (const x of [-0.42, 0.1]) g.detail.strut([x, sh.beltY + 0.01, sh.wsZ - 0.04], [x + 0.42, sh.beltY + 0.04, sh.wsZ - 0.1], 0.02, 0.012);
  }

  /** Roof lightbar with `n` lenses per colour. */
  private lightbar(g: Groups, width: number, y: number, z: number, n: number) {
    g.detail.c(C.black);
    for (const side of [-1, 1]) g.detail.box(0.06, 0.05, 0.36, side * (width / 2 - 0.08), y + 0.02, z, 0.01);
    g.detail.c(grey(0.18)).box(width, 0.06, 0.3, 0, y + 0.07, z, 0.02);
    const seg = (width - 0.2) / (2 * n);
    for (let k = 0; k < n; k++) {
      const x = 0.1 + seg * (k + 0.5);
      g.lamps.c(C.redLens).box(seg - 0.02, 0.1, 0.28, -x, y + 0.15, z, 0.025);
      g.lamps.c(C.blueLens).box(seg - 0.02, 0.1, 0.28, x, y + 0.15, z, 0.025);
      g.red.box(seg - 0.01, 0.11, 0.3, -x, y + 0.15, z, 0.025);
      g.blue.box(seg - 0.01, 0.11, 0.3, x, y + 0.15, z, 0.025);
    }
    g.lamps.c(C.head).box(0.18, 0.08, 0.28, 0, y + 0.14, z, 0.02);
    g.detail.c(grey(0.18)).box(width - 0.04, 0.03, 0.28, 0, y + 0.215, z, 0.012);
  }

  /** Thin glass panel between two points (windshields, rear windows). */
  private pane(g: Geo, a: P3, b: P3, width: number, out: number) {
    const dz = b[2] - a[2];
    const dy = b[1] - a[1];
    const l = Math.hypot(dz, dy) || 1;
    // Outward normal in (z,y) for a pane leaning back (front windshield) is (dy, -dz)/l.
    const nz = (dy / l) * out;
    const ny = (-dz / l) * out;
    g.strut([a[0], a[1] + ny, a[2] + nz], [b[0], b[1] + ny, b[2] + nz], width, 0.03);
  }

  /** Side window slab (profile in z,y) on both sides at |x| = x. */
  private sideWindows(g: Geo, x: number, poly: P2[]) {
    for (const side of [-1, 1]) g.extrude(poly, 0.01, { x: side * x, bevel: 0.006 });
  }

  /** Simple tail/brake/reverse cluster on a flat rear face. */
  private rearLights(g: Groups, W: number, zr: number, y: number, tall: boolean) {
    for (const side of [-1, 1]) {
      const x = side * (W / 2 - 0.12);
      const h = tall ? 0.42 : 0.16;
      g.lamps.c(C.tail).box(0.16, h, 0.05, x, y, zr - 0.005, 0.02);
      g.brake.box(0.17, h * 0.55, 0.05, x, y + h * 0.2, zr - 0.012, 0.02);
      g.lamps.c(C.amber).box(0.16, 0.07, 0.05, x, y - h / 2 - 0.05, zr - 0.005, 0.015);
      g.lamps.c(C.revDim).box(0.16, 0.07, 0.05, x, y - h / 2 - 0.13, zr - 0.005, 0.015);
      g.reverse.box(0.17, 0.075, 0.05, x, y - h / 2 - 0.13, zr - 0.012, 0.015);
    }
  }

  /** Grille, plate, headlights for flat-fronted vans/trucks. */
  private truckFront(g: Groups, W: number, zf: number, yLights: number, yGrille: number, grilleH: number, chromeGrille: boolean) {
    g.detail.c(chromeGrille ? C.chrome : C.trim).box(W * 0.5, grilleH, 0.05, 0, yGrille, zf, 0.02);
    g.detail.c(C.grille).box(W * 0.5 - 0.06, grilleH - 0.06, 0.05, 0, yGrille, zf + 0.01);
    g.detail.c(chromeGrille ? C.chrome : C.trim);
    for (let k = 0; k < 3; k++) g.detail.box(W * 0.5 - 0.08, 0.014, 0.012, 0, yGrille - grilleH / 2 + 0.06 + k * ((grilleH - 0.12) / 2), zf + 0.035);
    g.lamps.mirrorX(() => {
      g.lamps.c(C.head).box(0.3, 0.16, 0.06, W / 2 - 0.26, yLights, zf, 0.04);
      g.lamps.c(C.amber).box(0.1, 0.16, 0.06, W / 2 - 0.06, yLights, zf - 0.01, 0.03);
    });
    g.detail.mirrorX(() => g.detail.c(C.chrome).box(0.44, 0.2, 0.05, W / 2 - 0.2, yLights, zf - 0.02, 0.03));
  }

  private bumper(g: Geo, W: number, z: number, y: number, h: number, color: RGB, plateY?: number) {
    g.c(color).box(W + 0.04, h, 0.2, 0, y, z, 0.04);
    if (plateY !== undefined) g.c(C.plate).box(0.46, 0.11, 0.02, 0, plateY, z + Math.sign(z) * 0.105, 0.008);
  }

  private mirrorsTall(g: Groups, W: number, y: number, z: number, big: boolean) {
    g.detail.mirrorX(() => {
      g.detail.c(big ? C.chrome : C.black).strut([W / 2 - 0.02, y - 0.1, z], [W / 2 + 0.16, y, z - 0.04], 0.03, 0.03);
      g.detail.c(C.black).box(0.1, big ? 0.36 : 0.2, 0.08, W / 2 + 0.2, y, z - 0.05, 0.025);
    });
    g.glass.mirrorX(() => g.glass.box(0.08, big ? 0.32 : 0.17, 0.01, W / 2 + 0.2, y, z - 0.095));
  }

  // ------------------------------------------------------------------ models

  private pickup(g: Groups, W: number, L: number, wb: number, r: number, paint: RGB) {
    const zf = L / 2;
    const yb = 0.45;
    const ra = r + 0.08;
    const belt = 1.15;
    const bedFloor = 0.95;
    const cabRear = -0.45;
    const prof: P2[] = [
      [zf - 0.15, yb], [zf - 0.02, yb + 0.1], [zf, yb + 0.25], [zf, 1.0], [zf - 0.1, 1.08], [zf - 0.5, 1.12], [0.95, belt],
      [cabRear, belt], [cabRear, bedFloor], [-zf + 0.08, bedFloor], [-zf, bedFloor - 0.08], [-zf, yb + 0.15], [-zf + 0.12, yb],
      ...archedBottom(yb, [{ zc: -wb, ra, yc: r }, { zc: wb, ra, yc: r }]),
    ];
    g.body.c(paint).extrude(prof, W / 2, { bevel: 0.07 });
    // Cab.
    const cab: P2[] = [[0.98, belt - 0.03], [0.3, 1.77], [-0.3, 1.79], [cabRear + 0.02, 1.75], [cabRear + 0.02, belt - 0.03]];
    g.body.extrude(cab, W / 2 - 0.05, { bevel: 0.07 });
    this.pane(g.glass, [0, belt + 0.06, 0.9], [0, 1.69, 0.37], W - 0.36, 0.02);
    this.pane(g.glass, [0, belt + 0.1, cabRear + 0.02], [0, 1.67, cabRear + 0.02], W - 0.5, -0.02);
    this.sideWindows(g.glass, W / 2 - 0.05 + 0.002, [[0.8, belt + 0.07], [0.32, 1.67], [-0.33, 1.67], [-0.33, belt + 0.07]]);
    // Bed walls, floor, tailgate.
    const bedLen = zf + cabRear;
    const bedZ = (cabRear - zf) / 2;
    g.body.c(paint);
    for (const side of [-1, 1]) g.body.box(0.08, 0.45, bedLen, side * (W / 2 - 0.04), bedFloor + 0.22, bedZ, 0.02);
    g.body.box(W, 0.45, 0.08, 0, bedFloor + 0.22, -zf + 0.04, 0.02);
    g.body.box(W - 0.1, 0.12, 0.08, 0, bedFloor + 0.06, cabRear - 0.02, 0.02);
    g.detail.c(C.trim).box(W - 0.16, 0.02, bedLen - 0.1, 0, bedFloor + 0.01, bedZ);
    g.detail.c(C.black);
    for (let k = 0; k < 6; k++) g.detail.box(0.04, 0.025, bedLen - 0.15, -0.6 + k * 0.24, bedFloor + 0.025, bedZ);
    g.detail.c(C.chrome);
    for (const side of [-1, 1]) g.detail.box(0.05, 0.04, bedLen - 0.04, side * (W / 2 - 0.04), bedFloor + 0.46, bedZ);
    // Doors & handles.
    g.detail.mirrorX(() => {
      g.detail.c(C.black).box(0.01, belt - yb - 0.2, 0.012, W / 2 + 0.004, (belt + yb + 0.1) / 2, 0.95);
      g.detail.box(0.01, belt - yb - 0.2, 0.012, W / 2 + 0.004, (belt + yb + 0.1) / 2, cabRear + 0.04);
      g.detail.c(C.chrome).box(0.02, 0.035, 0.14, W / 2 + 0.012, belt - 0.12, cabRear + 0.2);
    });
    this.truckFront(g, W, zf + 0.01, 0.9, 0.78, 0.28, true);
    this.bumper(g.detail, W, zf + 0.06, yb + 0.12, 0.22, C.chrome, yb + 0.12);
    this.bumper(g.detail, W, -zf - 0.05, yb + 0.12, 0.2, C.chrome, yb + 0.12);
    this.rearLights(g, W, -zf, 1.08, true);
    this.mirrorsTall(g, W, belt + 0.12, 0.78, false);
  }

  private van(g: Groups, W: number, L: number, wb: number, r: number, paint: RGB) {
    const zf = L / 2;
    const yb = 0.42;
    const ra = r + 0.08;
    const belt = 1.14;
    const roof = 2.16;
    const wsBase = zf - 0.82;
    const wsTop = zf - 1.5;
    const prof: P2[] = [
      [zf - 0.15, yb], [zf - 0.02, yb + 0.1], [zf, yb + 0.25], [zf - 0.02, 0.96], [zf - 0.2, 1.08], [wsBase, belt],
      [wsTop, roof - 0.06], [wsTop - 0.22, roof], [-zf + 0.1, roof], [-zf, roof - 0.08], [-zf, yb + 0.15], [-zf + 0.12, yb],
      ...archedBottom(yb, [{ zc: -wb, ra, yc: r }, { zc: wb, ra, yc: r }]),
    ];
    g.body.c(paint).extrude(prof, W / 2, { bevel: 0.09 });
    this.pane(g.glass, [0, belt + 0.04, wsBase - 0.04], [0, roof - 0.1, wsTop + 0.02], W - 0.28, 0.02);
    const sx = W / 2 + 0.002;
    this.sideWindows(g.glass, sx, [[wsBase - 0.12, belt + 0.05], [wsTop - 0.03, roof - 0.2], [wsTop - 0.75, roof - 0.2], [wsTop - 0.75, belt + 0.05]]);
    this.sideWindows(g.glass, sx, [[wsTop - 0.95, belt + 0.05], [wsTop - 0.95, roof - 0.2], [-zf + 0.35, roof - 0.2], [-zf + 0.35, belt + 0.05]]);
    for (const side of [-1, 1]) g.glass.box(0.5, 0.6, 0.03, side * 0.42, roof - 0.55, -zf - 0.01, 0.02);
    // Sliding door rail and door lines.
    g.detail.mirrorX(() => {
      g.detail.c(C.black).box(0.012, 0.03, 1.6, W / 2 + 0.006, belt + 0.02, wsTop - 1.6);
      for (const z of [wsBase - 0.02, wsTop - 0.85, wsTop - 2.0]) g.detail.box(0.012, roof - yb - 0.35, 0.012, W / 2 + 0.006, (roof + yb) / 2 - 0.05, z);
      g.detail.c(C.chrome).box(0.02, 0.035, 0.14, W / 2 + 0.014, belt - 0.1, wsTop - 0.7);
      g.detail.c(C.trim).box(0.05, 0.1, wb * 2 - ra * 2 - 0.1, W / 2 - 0.02, yb + 0.05, 0);
    });
    g.detail.c(C.black).box(0.012, roof - yb - 0.4, 0.03, 0, (roof + yb) / 2, -zf - 0.01);
    this.truckFront(g, W, zf - 0.01, 0.88, 0.7, 0.22, false);
    this.bumper(g.detail, W, zf + 0.04, yb + 0.1, 0.2, C.trim, yb + 0.12);
    this.bumper(g.detail, W, -zf - 0.04, yb + 0.1, 0.2, C.trim, yb + 0.3);
    this.rearLights(g, W, -zf, 1.25, true);
    g.brake.box(0.4, 0.04, 0.03, 0, roof - 0.08, -zf - 0.01);
    this.mirrorsTall(g, W, belt + 0.18, wsBase - 0.1, false);
    // Roof rack bars.
    g.detail.c(C.silver);
    for (const z of [-1.5, -0.3, 0.6]) g.detail.box(W - 0.3, 0.04, 0.05, 0, roof + 0.06, z, 0.015);
    for (const side of [-1, 1]) g.detail.box(0.05, 0.05, 2.6, side * (W / 2 - 0.18), roof + 0.03, -0.45, 0.015);
  }

  private ambulance(g: Groups, W: number, L: number, wb: number, r: number, paint: RGB) {
    const zf = L / 2;
    const yb = 0.48;
    const ra = r + 0.08;
    const belt = 1.2;
    const cabRoof = 1.98;
    const wsBase = zf - 0.82;
    const wsTop = zf - 1.42;
    const boxFront = zf - 2.05;
    const prof: P2[] = [
      [zf - 0.15, yb], [zf - 0.02, yb + 0.1], [zf, yb + 0.26], [zf - 0.02, 1.02], [zf - 0.2, 1.14], [wsBase, belt],
      [wsTop, cabRoof - 0.06], [wsTop - 0.2, cabRoof], [boxFront - 0.2, cabRoof], [boxFront - 0.2, 0.95], [-zf + 0.1, 0.95], [-zf, 0.88],
      [-zf, yb + 0.15], [-zf + 0.12, yb],
      ...archedBottom(yb, [{ zc: -wb, ra, yc: r }, { zc: wb, ra, yc: r }]),
    ];
    g.body.c(paint).extrude(prof, W / 2 - 0.02, { bevel: 0.08 });
    this.pane(g.glass, [0, belt + 0.04, wsBase - 0.04], [0, cabRoof - 0.1, wsTop + 0.02], W - 0.3, 0.02);
    this.sideWindows(g.glass, W / 2 - 0.02 + 0.002, [[wsBase - 0.12, belt + 0.05], [wsTop - 0.02, cabRoof - 0.16], [boxFront + 0.12, cabRoof - 0.16], [boxFront + 0.12, belt + 0.05]]);
    // Patient module.
    const bw = W + 0.06;
    const boxLen = boxFront + zf;
    const bzc = (boxFront - zf) / 2;
    const top = 2.72;
    const boxProf: P2[] = [[boxFront, 0.62], [boxFront, top], [-zf, top], [-zf, 0.62], ...archedBottom(0.62, [{ zc: -wb, ra, yc: r }])];
    g.body.c(paint).extrude(boxProf, bw / 2, { bevel: 0.08 });
    g.detail.c(C.trim);
    for (const [z0, z1] of [[boxFront - 0.05, -wb + ra + 0.02], [-wb - ra - 0.02, -zf + 0.05]]) g.detail.box(bw + 0.01, 0.14, z0 - z1, 0, 0.7, (z0 + z1) / 2, 0.03);
    // Red band and roof AC unit.
    g.detail.c(rgb("#d62d20")).box(bw + 0.012, 0.1, boxLen - 0.12, 0, top - 0.25, bzc);
    g.detail.c(grey(0.85)).box(0.9, 0.16, 0.8, 0, top + 0.08, bzc + 0.4, 0.04);
    g.detail.c(grey(0.5)).box(0.6, 0.02, 0.5, 0, top + 0.17, bzc + 0.4);
    // Side door on the module.
    g.detail.mirrorX(() => {
      g.detail.c(C.black);
      g.detail.box(0.012, 1.7, 0.012, bw / 2 + 0.002, 1.62, boxFront - 0.2);
      g.detail.box(0.012, 1.7, 0.012, bw / 2 + 0.002, 1.62, boxFront - 1.05);
      g.detail.c(C.chrome).box(0.02, 0.04, 0.16, bw / 2 + 0.01, 1.35, boxFront - 0.9);
    });
    // Rear doors with windows, handles, step.
    const zr = -zf;
    g.detail.c(C.black).box(0.015, top - 0.75, 0.02, 0, (top + 0.72) / 2, zr - 0.012);
    for (const side of [-1, 1]) g.glass.box(0.55, 0.5, 0.02, side * 0.42, 2.0, zr - 0.012, 0.02);
    g.detail.c(C.chrome).box(0.04, 0.16, 0.03, 0.08, 1.4, zr - 0.02);
    g.detail.c(C.silver).box(1.4, 0.06, 0.35, 0, 0.6, zr - 0.15, 0.02);
    this.rearLights(g, bw, zr, 1.3, true);
    g.brake.box(0.4, 0.05, 0.03, 0, top - 0.08, zr - 0.012);
    // Beacons on module corners (front pair flash red/blue, rear pair too).
    for (const [x, z, red] of [[-1, boxFront - 0.12, true], [1, boxFront - 0.12, false], [-1, zr + 0.12, true], [1, zr + 0.12, false]] as const) {
      const px = x * (bw / 2 - 0.12);
      g.detail.c(C.black).box(0.22, 0.05, 0.22, px, top + 0.02, z);
      g.lamps.c(red ? C.redLens : C.blueLens).box(0.18, 0.12, 0.18, px, top + 0.1, z, 0.04);
      (red ? g.red : g.blue).box(0.19, 0.13, 0.19, px, top + 0.1, z, 0.04);
    }
    // Side flashers.
    g.lamps.mirrorX(() => g.lamps.c(C.redLens).box(0.03, 0.1, 0.25, bw / 2 + 0.005, top - 0.45, bzc));
    g.red.mirrorX(() => g.red.box(0.035, 0.11, 0.26, bw / 2 + 0.008, top - 0.45, bzc));
    // Cab lightbar.
    this.lightbar(g, 1.3, cabRoof + 0.01, wsTop - 0.3, 3);
    // Front.
    this.truckFront(g, W - 0.04, zf - 0.01, 0.9, 0.72, 0.24, false);
    this.bumper(g.detail, W, zf + 0.04, yb + 0.1, 0.22, C.trim, yb + 0.12);
    g.detail.mirrorX(() => g.detail.c(C.trim).box(0.05, 0.1, wb * 2 - ra * 2 - 0.1, W / 2 - 0.04, yb + 0.05, 0));
    this.mirrorsTall(g, W, belt + 0.2, wsBase - 0.1, false);
    return { w: bw, len: boxLen, zc: bzc };
  }

  private fireTruck(g: Groups, W: number, L: number, wb: number, r: number, paint: RGB) {
    const zf = L / 2;
    const yb = 0.78;
    const ra = r + 0.09;
    const cabBack = zf - 2.7;
    const cabTop = 2.5;
    const white = grey(0.97);
    // Cab with a raked windshield.
    const cab: P2[] = [
      [zf, yb + 0.02], [zf + 0.02, 1.5], [zf - 0.12, cabTop - 0.05], [zf - 0.3, cabTop], [cabBack, cabTop], [cabBack, yb],
      ...archedBottom(yb, [{ zc: wb, ra, yc: r }]),
    ];
    g.body.c(paint).extrude(cab, W / 2, { bevel: 0.09 });
    g.body.c(white).box(W - 0.3, 0.1, 1.6, 0, cabTop + 0.04, zf - 1.0, 0.04);
    this.pane(g.glass, [0, 1.58, zf + 0.025], [0, cabTop - 0.12, zf - 0.1], W - 0.3, 0.015);
    this.sideWindows(g.glass, W / 2 + 0.002, [[zf - 0.2, 1.55], [zf - 0.25, cabTop - 0.14], [zf - 1.15, cabTop - 0.14], [zf - 1.15, 1.55]]);
    this.sideWindows(g.glass, W / 2 + 0.002, [[zf - 1.3, 1.55], [zf - 1.3, cabTop - 0.14], [cabBack + 0.15, cabTop - 0.14], [cabBack + 0.15, 1.55]]);
    // White band across the cab front + door lines.
    g.detail.c(white).box(W + 0.01, 0.12, 2.38, 0, 1.42, zf - 1.19, 0.02);
    g.detail.mirrorX(() => {
      g.detail.c(C.black);
      for (const z of [zf - 0.12, zf - 1.22, cabBack + 0.05]) g.detail.box(0.012, cabTop - yb - 0.25, 0.012, W / 2 + 0.004, (cabTop + yb) / 2, z);
      g.detail.c(C.chrome);
      // Grab rails and steps.
      g.detail.strut([W / 2 + 0.06, 1.0, zf - 0.18], [W / 2 + 0.06, 2.1, zf - 0.18], 0.03, 0.03);
      g.detail.strut([W / 2 + 0.06, 1.0, cabBack + 0.12], [W / 2 + 0.06, 2.1, cabBack + 0.12], 0.03, 0.03);
      g.detail.c(C.silver).box(0.34, 0.05, 0.9, W / 2 - 0.1, 0.72, zf - 0.7);
      g.detail.box(0.34, 0.05, 0.9, W / 2 - 0.1, 0.72, zf - 1.75);
    });
    // Chrome front: big grille, bumper, lights.
    g.detail.c(C.chrome).box(1.2, 0.62, 0.05, 0, 1.05, zf + 0.02, 0.03);
    g.detail.c(C.grille).box(1.1, 0.52, 0.05, 0, 1.05, zf + 0.035);
    g.detail.c(C.chrome);
    for (let k = 0; k < 6; k++) g.detail.box(1.08, 0.018, 0.02, 0, 0.83 + k * 0.088, zf + 0.06);
    this.bumper(g.detail, W, zf + 0.12, 0.62, 0.3, C.chrome, 0.62);
    g.lamps.mirrorX(() => {
      g.lamps.c(C.head).box(0.32, 0.2, 0.06, W / 2 - 0.3, 1.0, zf + 0.025, 0.05);
      g.lamps.c(C.amber).box(0.12, 0.2, 0.06, W / 2 - 0.08, 1.0, zf + 0.015, 0.03);
      g.lamps.c(C.redLens).box(0.16, 0.08, 0.03, W / 2 - 0.3, 1.24, zf + 0.025, 0.02);
    });
    g.red.mirrorX(() => g.red.box(0.17, 0.09, 0.03, W / 2 - 0.3, 1.24, zf + 0.03, 0.02));
    g.detail.mirrorX(() => g.detail.c(C.chrome).box(0.48, 0.42, 0.04, W / 2 - 0.24, 1.08, zf + 0.012, 0.03));
    this.mirrorsTall(g, W, 1.95, zf - 0.25, true);
    // Cab lightbar.
    this.lightbar(g, 1.9, cabTop + 0.08, zf - 0.55, 4);

    // Body with roller-shutter compartments.
    const bodyTop = 2.6;
    const bz0 = cabBack - 0.06;
    const bodyProf: P2[] = [
      [bz0, yb], [bz0, bodyTop], [-zf + 0.06, bodyTop], [-zf, bodyTop - 0.06], [-zf, yb],
      ...archedBottom(yb, [{ zc: -wb - 0.575, ra, yc: r, span: 1.15 }]),
    ];
    g.body.c(paint).extrude(bodyProf, W / 2, { bevel: 0.07 });
    const shTop = bodyTop - 0.95;
    const shutters: [number, number, number, number][] = [
      [bz0 - 0.15, -wb + ra + 0.12, yb + 0.1, shTop],
      [-wb + ra - 0.02, -zf + 0.15, r + ra + 0.1, shTop],
    ];
    g.detail.mirrorX(() => {
      for (const [z0, z1, y0, y1] of shutters) {
        if (z0 - z1 < 0.4) continue;
        const len = z0 - z1;
        // Split long runs into separate doors.
        const doors = Math.max(1, Math.round(len / 1.4));
        const dl = len / doors;
        for (let d = 0; d < doors; d++) {
          const dz = z0 - dl * (d + 0.5);
          g.detail.c(C.silver).box(0.03, y1 - y0, dl - 0.08, W / 2 + 0.008, (y0 + y1) / 2, dz, 0.01);
          g.detail.c(grey(0.4));
          const ribs = Math.floor((y1 - y0) / 0.09);
          for (let k = 1; k < ribs; k++) g.detail.box(0.01, 0.012, dl - 0.1, W / 2 + 0.024, y0 + k * 0.09, dz);
          g.detail.c(C.chrome).box(0.03, 0.04, 0.3, W / 2 + 0.03, y0 + 0.08, dz);
        }
      }
    });
    // Body top rails, ladder rest, hose reels, rear step and lights.
    g.detail.c(C.chrome);
    for (const side of [-1, 1]) g.detail.box(0.04, 0.04, bz0 + zf - 0.2, side * (W / 2 - 0.05), bodyTop + 0.12, (bz0 - zf) / 2);
    for (const z of [bz0 - 0.4, -zf + 0.4]) {
      for (const side of [-1, 1]) g.detail.box(0.04, 0.12, 0.04, side * (W / 2 - 0.05), bodyTop + 0.06, z);
    }
    g.detail.c(grey(0.25)).box(1.1, 0.12, 0.2, 0, bodyTop + 0.06, bz0 - 0.4);
    const rz = -zf - 0.1;
    for (const side of [-1, 1]) {
      const x = side * 0.55;
      g.detail.c(C.silver).cyl(0.24, 0.36, "x", x, 1.6, rz, 16);
      g.detail.c(rgb("#f2c230"));
      for (let k = 0; k < 3; k++) g.detail.torus(0.21, 0.045, x - 0.11 + k * 0.11, 1.6, rz, 14, 5);
      g.detail.c(C.chrome).cyl(0.28, 0.025, "x", x - 0.19, 1.6, rz, 16);
      g.detail.cyl(0.28, 0.025, "x", x + 0.19, 1.6, rz, 16);
    }
    g.detail.c(C.silver).box(W - 0.2, 0.06, 0.45, 0, 0.72, -zf - 0.2);
    g.detail.c(C.black).box(W - 0.1, 0.25, 0.1, 0, 0.9, -zf - 0.02);
    this.rearLights(g, W, -zf, 1.35, true);
    // Rear beacons.
    for (const [x, red] of [[-1, true], [1, false]] as const) {
      const px = x * (W / 2 - 0.15);
      g.lamps.c(red ? C.redLens : C.blueLens).box(0.18, 0.14, 0.18, px, bodyTop + 0.1, -zf + 0.15, 0.04);
      (red ? g.red : g.blue).box(0.19, 0.15, 0.19, px, bodyTop + 0.1, -zf + 0.15, 0.04);
    }
    // Side marker lights along the body.
    g.lamps.mirrorX(() => {
      for (const z of [bz0 - 0.2, -1.5, -zf + 0.2]) g.lamps.c(C.amber).box(0.02, 0.05, 0.1, W / 2 + 0.01, yb + 0.06, z);
    });
    // Chassis rails visible under the body.
    g.detail.c(C.black).box(W - 0.9, 0.3, L - 1.2, 0, 0.62, -0.2);
  }

  /** Aerial ladder: turntable, truss rails and rungs along +z (length 6.4). */
  private ladder(): Mesh {
    const g = new Geo();
    const red = rgb("#c81e1e");
    g.c(grey(0.3)).cyl(0.62, 0.18, "y", 0, -0.18, 0, 18);
    g.c(red).box(1.0, 0.4, 1.0, 0, 0.05, 0.1, 0.06);
    g.c(C.chrome).cyl(0.12, 1.1, "x", 0, 0.12, 0.25, 10);
    const len = 6.4;
    g.c(C.silver);
    for (const side of [-1, 1]) {
      const x = side * 0.45;
      g.box(0.07, 0.1, len, x, 0.12, len / 2, 0.015);
      g.box(0.05, 0.05, len - 0.3, x, 0.52, len / 2 + 0.1, 0.012);
      for (let k = 0; k <= 8; k++) {
        const z = 0.25 + k * ((len - 0.5) / 8);
        g.box(0.04, 0.4, 0.04, x, 0.32, z);
        if (k < 8) g.strut([x, 0.14, z], [x, 0.5, z + (len - 0.5) / 8], 0.03, 0.03);
      }
    }
    g.c(C.chrome);
    for (let k = 0; k < 17; k++) g.cyl(0.022, 0.86, "x", 0, 0.12, 0.25 + k * 0.37, 6);
    g.c(red).box(1.0, 0.12, 0.1, 0, 0.14, len - 0.02, 0.03);
    const mesh = g.toMesh("ladder-fire", this.scene);
    mesh.material = this.mats.detail;
    this.hide(mesh);
    return mesh;
  }

  /** Two side planes with a livery texture. */
  private decal(kind: Parameters<typeof liveryTexture>[1], width: number, length: number, height: number, y: number, z: number): Mesh {
    const left = MeshBuilder.CreatePlane("decal-l", { width: length, height }, this.scene);
    left.rotation.y = Math.PI / 2;
    left.position.set(-width / 2, y, z);
    left.bakeCurrentTransformIntoVertices();
    const right = MeshBuilder.CreatePlane("decal-r", { width: length, height }, this.scene);
    right.rotation.y = -Math.PI / 2;
    right.position.set(width / 2, y, z);
    right.bakeCurrentTransformIntoVertices();
    const m = new StandardMaterial(`decal-${kind}`, this.scene);
    m.diffuseTexture = liveryTexture(this.scene, kind);
    m.diffuseTexture.hasAlpha = true;
    m.specularColor = new Color3(0.5, 0.5, 0.5);
    m.specularPower = 120;
    m.zOffset = -2;
    const merged = Mesh.MergeMeshes([left, right], true, true)!;
    merged.name = `decal-${kind}`;
    merged.material = m;
    this.hide(merged);
    return merged;
  }
}
