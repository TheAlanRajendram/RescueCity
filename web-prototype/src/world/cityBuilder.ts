import {
  Color3,
  Matrix,
  Mesh,
  MeshBuilder,
  Quaternion,
  StandardMaterial,
  Texture,
  TransformNode,
  Vector3,
  Vector4,
  VertexBuffer,
  VertexData,
  type Scene,
} from "@babylonjs/core";
import {
  BLOCK, CITY_MAX, CITY_MIN, GRID, ROAD_W, SIDEWALK, WATER_Z, WORLD_MAX_X, WORLD_MIN_X, roadPos,
  type Building, type City,
} from "./cityGen";
import * as T from "./textures";
import { NIGHT_TILES, facadeSet } from "./facades";
import { Rng } from "../core/rng";

export const hex = (h: string) => Color3.FromHexString(h);

const TINTS: Record<T.FacadeKind, string[]> = {
  tower: ["#d4e6f7", "#d9ebe2", "#efe5d6", "#cdd5ee"],
  office: ["#ece5d8", "#d7dce2", "#e9d9c4", "#d2dcd3"],
  shop: ["#c96f55", "#b85c48", "#dba57d", "#e3cba4", "#a3bacc", "#d6bcdc"],
  house: ["#f6d9a6", "#a9d9f2", "#f2b9b9", "#c9e8b1", "#fff3c4", "#d8caf2", "#f9c9a2", "#ececec"],
  warehouse: ["#a7b8c8", "#c8b8a0", "#b0c8b0", "#d0d0d0"],
  station: ["#ffffff"],
};
const ROOF_TINTS = ["#9c4434", "#4d5866", "#6e523c", "#34557a"];
const STATION_TINT = { police: "#dfe7f5", fire: "#f3ddd2", hospital: "#f4f7f6" } as const;
const CONTAINER_COLORS = ["#c0392b", "#2471a3", "#239b56", "#d68910", "#7d3c98", "#17a589"];

function colorize(mesh: Mesh, c: Color3) {
  const n = mesh.getTotalVertices();
  const arr = new Float32Array(n * 4);
  for (let i = 0; i < n; i++) {
    arr[i * 4] = c.r;
    arr[i * 4 + 1] = c.g;
    arr[i * 4 + 2] = c.b;
    arr[i * 4 + 3] = 1;
  }
  mesh.setVerticesData(VertexBuffer.ColorKind, arr);
}

/** Accumulates thin-instance transforms (and optional colors) for one template mesh. */
export class InstanceBatch {
  private matrices: number[] = [];
  private colors: number[] = [];
  private tmp = new Matrix();
  constructor(
    readonly mesh: Mesh,
    private withColor = false,
  ) {}

  add(x: number, y: number, z: number, rotY = 0, sx = 1, sy = sx, sz = sx, color?: Color3) {
    Matrix.ComposeToRef(new Vector3(sx, sy, sz), Quaternion.RotationAxis(Vector3.Up(), rotY), new Vector3(x, y, z), this.tmp);
    const start = this.matrices.length;
    this.matrices.length += 16;
    this.tmp.copyToArray(this.matrices as unknown as Float32Array, start);
    if (this.withColor) {
      const c = color ?? Color3.White();
      this.colors.push(c.r, c.g, c.b, 1);
    }
  }

  get count() {
    return this.matrices.length / 16;
  }

  commit() {
    if (this.count === 0) {
      this.mesh.setEnabled(false);
      return;
    }
    this.mesh.thinInstanceSetBuffer("matrix", new Float32Array(this.matrices), 16, true);
    if (this.withColor) this.mesh.thinInstanceSetBuffer("color", new Float32Array(this.colors), 4, true);
    this.mesh.freezeWorldMatrix();
    this.mesh.alwaysSelectAsActiveMesh = false;
  }
}

export function mat(scene: Scene, name: string, color: string | Color3, opts: Partial<{ tex: Texture; spec: number; emissive: Color3; vertexColors: boolean }> = {}) {
  const m = new StandardMaterial(name, scene);
  m.diffuseColor = typeof color === "string" ? hex(color) : color;
  m.specularColor = new Color3(opts.spec ?? 0.08, opts.spec ?? 0.08, opts.spec ?? 0.08);
  if (opts.tex) m.diffuseTexture = opts.tex;
  if (opts.emissive) m.emissiveColor = opts.emissive;
  return m;
}

export interface SignalMaterials {
  ns: Record<"red" | "yellow" | "green", StandardMaterial>;
  ew: Record<"red" | "yellow" | "green", StandardMaterial>;
}

export interface CityVisuals {
  shadowCasters: Mesh[];
  receivers: Mesh[];
  setNight(f: number): void;
  setSignals(ns: "red" | "yellow" | "green", ew: "red" | "yellow" | "green"): void;
  update(dt: number): void;
  hydrantMeshes: Mesh[];
}

/** Builds all static city meshes from generated city data. */
export function buildCity(scene: Scene, city: City): CityVisuals {
  const root = new TransformNode("city", scene);
  const rng = new Rng(city.seed + 99);
  const casters: Mesh[] = [];
  const receivers: Mesh[] = [];

  // ---------- Materials ----------
  const facadeKinds: T.FacadeKind[] = ["tower", "office", "shop", "house", "warehouse", "station"];
  const facadeMats = new Map<T.FacadeKind, StandardMaterial>();
  for (const k of facadeKinds) {
    const fs = facadeSet(scene, k);
    fs.night.uScale = fs.night.vScale = 1 / NIGHT_TILES;
    const m = mat(scene, `facade-${k}`, "#ffffff", { tex: fs.albedo, spec: k === "tower" ? 0.35 : 0.06 });
    m.specularPower = 48;
    m.bumpTexture = fs.normal;
    m.emissiveTexture = fs.night;
    m.emissiveColor = Color3.Black();
    facadeMats.set(k, m);
  }
  const roofMat = mat(scene, "roof", "#ffffff", { tex: T.roofTexture(scene) });
  roofMat.backFaceCulling = false;
  const flatRoofMat = mat(scene, "flat-roof", "#9a9a98", { tex: T.concreteTexture(scene) });
  const trimMat = mat(scene, "trim", "#ffffff");
  const concrete = T.concreteTexture(scene);
  const sidewalkMat = mat(scene, "sidewalk", "#ffffff", { tex: concrete });
  const markingMat = mat(scene, "marking", "#f2f2f2", { emissive: new Color3(0.25, 0.25, 0.25) });
  const yellowMarkMat = mat(scene, "marking-yellow", "#f5c518", { emissive: new Color3(0.2, 0.16, 0.02) });
  const waterMat = mat(scene, "water", "#1d5a7a", { spec: 0.9 });
  waterMat.specularPower = 96;
  const waterBump = T.waterNormalTexture(scene);
  waterBump.uScale = waterBump.vScale = 60;
  waterMat.bumpTexture = waterBump;
  waterMat.alpha = 0.94;
  const pondMat = mat(scene, "pond", "#1d5a7a", { spec: 0.9 });
  pondMat.specularPower = 96;
  const pondBump = T.waterNormalTexture(scene);
  pondBump.uScale = pondBump.vScale = 4;
  pondMat.bumpTexture = pondBump;
  pondMat.alpha = 0.94;
  // Note: materials/DynamicTextures are created fresh rather than cloned (clones never become ready).
  const tiled = (name: string, make: (s: Scene) => Texture, u: number, v = u, color = "#ffffff") => {
    const t = make(scene);
    t.uScale = u;
    t.vScale = v;
    return mat(scene, name, color, { tex: t });
  };

  // ---------- Ground ----------
  const outer = MeshBuilder.CreateGround("outer-grass", { width: 3200, height: 3200 }, scene);
  outer.position.y = -0.12;
  outer.material = tiled("outer-grass-mat", T.grassTexture, 320);
  receivers.push(outer);

  const citySize = CITY_MAX - CITY_MIN;
  const road = MeshBuilder.CreateGround("roads", { width: citySize, height: citySize }, scene);
  road.position.y = 0;
  road.material = tiled("roads-mat", T.asphaltTexture, citySize / 14);
  receivers.push(road);

  // Quay between the city and the water.
  const quayDepth = CITY_MIN - WATER_Z;
  const quay = MeshBuilder.CreateBox("quay", { width: WORLD_MAX_X - WORLD_MIN_X, height: 3, depth: quayDepth }, scene);
  quay.position.set((WORLD_MAX_X + WORLD_MIN_X) / 2, -1.49, CITY_MIN - quayDepth / 2);
  quay.material = tiled("quay-mat", T.concreteTexture, (WORLD_MAX_X - WORLD_MIN_X) / 6, 1);
  receivers.push(quay);

  const water = MeshBuilder.CreateGround("sea", { width: 3200, height: 1600 }, scene);
  water.position.set(0, -1.0, WATER_Z - 800);
  water.material = waterMat;

  // ---------- Blocks: sidewalks, lawns, plazas ----------
  const slabs: Mesh[] = [];
  const lawns: Mesh[] = [];
  const lots: Mesh[] = [];
  const paths: Mesh[] = [];
  const inner = BLOCK - SIDEWALK * 2;
  for (const b of city.blocks) {
    const slab = MeshBuilder.CreateBox(`slab${b.index}`, {
      width: BLOCK, height: 0.16, depth: BLOCK,
      faceUV: [
        new Vector4(0, 0, BLOCK / 4, 0.04), new Vector4(0, 0, BLOCK / 4, 0.04), new Vector4(0, 0, BLOCK / 4, 0.04),
        new Vector4(0, 0, BLOCK / 4, 0.04), new Vector4(0, 0, BLOCK / 4, BLOCK / 4), new Vector4(0, 0, 1, 1),
      ],
    }, scene);
    slab.position.set(b.cx, 0.08, b.cz);
    slabs.push(slab);
    const green = b.district === "park" || b.district === "suburbs" || b.special;
    const gray = b.district === "industrial" || b.district === "harbor";
    if (green || gray) {
      const lawn = MeshBuilder.CreateGround(`lawn${b.index}`, { width: inner, height: inner }, scene);
      lawn.position.set(b.cx, 0.19, b.cz);
      (gray ? lots : lawns).push(lawn);
    }
    if (b.special) {
      // Concrete apron in front of stations.
      const apron = MeshBuilder.CreateGround(`apron${b.index}`, { width: inner, height: 56 }, scene);
      apron.position.set(b.cx, 0.23, b.z0 + SIDEWALK + 28);
      lots.push(apron);
    }
    if (b.district === "park") {
      for (const [w, d] of [[inner, 3.2], [3.2, inner]]) {
        const p = MeshBuilder.CreateGround(`path${b.index}-${w}`, { width: w, height: d }, scene);
        p.position.set(b.cx, 0.215, b.cz);
        paths.push(p);
      }
      if (b.pond) {
        const pond = MeshBuilder.CreateDisc(`pond${b.index}`, { radius: b.pond.r, tessellation: 40 }, scene);
        pond.rotation.x = Math.PI / 2;
        pond.position.set(b.pond.x, 0.24, b.pond.z);
        pond.material = pondMat;
        const rim = MeshBuilder.CreateTorus(`pondrim${b.index}`, { diameter: b.pond.r * 2, thickness: 0.6, tessellation: 40 }, scene);
        rim.position.set(b.pond.x, 0.2, b.pond.z);
        rim.material = sidewalkMat;
      }
    }
  }
  const slabMesh = Mesh.MergeMeshes(slabs, true, true)!;
  slabMesh.name = "sidewalks";
  slabMesh.material = sidewalkMat;
  receivers.push(slabMesh);
  if (lawns.length) {
    const lawnMesh = Mesh.MergeMeshes(lawns, true, true)!;
    lawnMesh.material = tiled("lawn-mat", T.grassTexture, 10);
    receivers.push(lawnMesh);
  }
  if (lots.length) {
    const lotMesh = Mesh.MergeMeshes(lots, true, true)!;
    lotMesh.material = tiled("lot-mat", T.asphaltTexture, 8, 8, "#d0d0d0");
    receivers.push(lotMesh);
  }
  if (paths.length) {
    const pathMesh = Mesh.MergeMeshes(paths, true, true)!;
    pathMesh.material = mat(scene, "park-path", "#d8c7a0");
    receivers.push(pathMesh);
  }

  // ---------- Road markings ----------
  const dash = MeshBuilder.CreateGround("dash", { width: 0.16, height: 3 }, scene);
  const dashBatch = new InstanceBatch(dash);
  const stripe = MeshBuilder.CreateGround("stripe", { width: 0.7, height: 4.2 }, scene);
  const stripeBatch = new InstanceBatch(stripe);
  const stopLine = MeshBuilder.CreateGround("stop", { width: ROAD_W / 2 - 0.6, height: 0.45 }, scene);
  const stopBatch = new InstanceBatch(stopLine);
  for (let a = 0; a <= GRID; a++) {
    for (let s = 0; s < GRID; s++) {
      const start = roadPos(s) + ROAD_W / 2 + 7;
      const end = roadPos(s + 1) - ROAD_W / 2 - 7;
      for (let p = start; p < end; p += 6) {
        dashBatch.add(roadPos(a), 0.03, p + 1.5, 0);
        dashBatch.add(p + 1.5, 0.03, roadPos(a), Math.PI / 2);
      }
    }
  }
  for (const n of city.nodes) {
    for (let k = 0; k < 4; k++) {
      const rot = (k * Math.PI) / 2;
      const fx = Math.sin(rot);
      const fz = Math.cos(rot);
      const exists = n.neighbors.some((id) => {
        const o = city.nodes[id];
        return Math.sign(o.x - n.x) === Math.round(fx) && Math.sign(o.z - n.z) === Math.round(fz);
      });
      if (!exists) continue;
      const d = ROAD_W / 2 + 2.6;
      for (let s = -5; s <= 5; s++) {
        const off = s * 1.25;
        stripeBatch.add(n.x + fx * d + fz * off, 0.035, n.z + fz * d - fx * off, rot);
      }
      // Stop line on the incoming lane (right-hand traffic).
      const sd = ROAD_W / 2 + 5.2;
      stopBatch.add(n.x + fx * sd - fz * (ROAD_W / 4), 0.035, n.z + fz * sd + fx * (ROAD_W / 4), rot);
    }
  }
  dash.material = yellowMarkMat;
  stripe.material = markingMat;
  stopLine.material = markingMat;
  dashBatch.commit();
  stripeBatch.commit();
  stopBatch.commit();

  // ---------- Buildings ----------
  const groups = new Map<string, Mesh[]>();
  const pushGroup = (key: string, m: Mesh) => {
    let arr = groups.get(key);
    if (!arr) groups.set(key, (arr = []));
    arr.push(m);
  };
  const chunkOf = (b: Building) => {
    const blk = city.blocks[b.block];
    return `${Math.floor(blk.i / 3)}_${Math.floor(blk.j / 3)}`;
  };

  for (const b of city.buildings) {
    const kind: T.FacadeKind =
      b.kind === "police" || b.kind === "fire" || b.kind === "hospital" ? "station" : (b.kind as T.FacadeKind);
    const [tw, th] = T.FACADE_TILE[kind];
    const uW = Math.max(1, Math.round(b.w / tw));
    const uD = Math.max(1, Math.round(b.d / tw));
    const vH = Math.max(1, Math.round(b.h / th));
    const box = MeshBuilder.CreateBox(`b${b.id}`, {
      width: b.w, height: b.h, depth: b.d, wrap: true,
      faceUV: [
        new Vector4(0, 0, uW, vH), new Vector4(0, 0, uW, vH), new Vector4(0, 0, uD, vH),
        new Vector4(0, 0, uD, vH), new Vector4(0, 0, 0.01, 0.01), new Vector4(0, 0, 0.01, 0.01),
      ],
    }, scene);
    box.position.set(b.x, b.h / 2, b.z);
    box.bakeCurrentTransformIntoVertices();
    const tint =
      kind === "station"
        ? hex(STATION_TINT[b.kind as keyof typeof STATION_TINT])
        : hex(TINTS[kind][b.color % TINTS[kind].length]);
    colorize(box, tint);
    pushGroup(`${chunkOf(b)}|${kind}`, box);

    if (b.roof === "gable") {
      const roof = gableRoof(scene, b, hex(ROOF_TINTS[b.variant % ROOF_TINTS.length]));
      pushGroup(`${chunkOf(b)}|roof`, roof);
      // Door and a chimney.
      const blk = city.blocks[b.block];
      const toRoadX = b.x - blk.cx;
      const toRoadZ = b.z - blk.cz;
      const door = MeshBuilder.CreateBox("door", { width: 1.2, height: 2.2, depth: 0.15 }, scene);
      if (Math.abs(toRoadX) > Math.abs(toRoadZ)) {
        door.rotation.y = Math.PI / 2;
        door.position.set(b.x + Math.sign(toRoadX) * (b.w / 2 + 0.05), 1.1, b.z);
      } else {
        door.position.set(b.x, 1.1, b.z + Math.sign(toRoadZ) * (b.d / 2 + 0.05));
      }
      door.bakeCurrentTransformIntoVertices();
      colorize(door, hex(rng.pick(["#7a4a2a", "#2f5f8a", "#a33a3a", "#3d6b3d"])));
      pushGroup(`${chunkOf(b)}|trim`, door);
      const chim = MeshBuilder.CreateBox("chim", { width: 0.8, height: 2.4, depth: 0.8 }, scene);
      chim.position.set(b.x + b.w * 0.25, b.h + 1.4, b.z + b.d * 0.15);
      chim.bakeCurrentTransformIntoVertices();
      colorize(chim, hex("#8a6f60"));
      pushGroup(`${chunkOf(b)}|trim`, chim);
    } else {
      const cap = MeshBuilder.CreateBox("cap", { width: b.w - 0.6, height: 0.3, depth: b.d - 0.6 }, scene);
      cap.position.set(b.x, b.h + 0.05, b.z);
      cap.bakeCurrentTransformIntoVertices();
      colorize(cap, Color3.White());
      pushGroup(`${chunkOf(b)}|flat`, cap);
      const parapet = MeshBuilder.CreateBox("parapet", { width: b.w + 0.3, height: 0.7, depth: b.d + 0.3 }, scene);
      parapet.position.set(b.x, b.h + 0.35, b.z);
      parapet.bakeCurrentTransformIntoVertices();
      colorize(parapet, tint.scale(0.8));
      pushGroup(`${chunkOf(b)}|trim`, parapet);
      const units = b.kind === "tower" || b.kind === "office" ? rng.int(1, 4) : b.kind === "warehouse" ? 2 : rng.int(0, 2);
      for (let u = 0; u < units; u++) {
        const ac = MeshBuilder.CreateBox("ac", { width: rng.range(2, 5), height: rng.range(1.2, 2.6), depth: rng.range(2, 4) }, scene);
        ac.position.set(b.x + rng.range(-b.w / 4, b.w / 4), b.h + 1, b.z + rng.range(-b.d / 4, b.d / 4));
        ac.bakeCurrentTransformIntoVertices();
        colorize(ac, hex("#a9adb2"));
        pushGroup(`${chunkOf(b)}|trim`, ac);
      }
      if (b.kind === "shop") {
        // Colorful awning above the shop front facing the nearest road.
        const blk = city.blocks[b.block];
        const dx = b.x - blk.cx;
        const dz = b.z - blk.cz;
        const aw = MeshBuilder.CreateBox("awning", { width: Math.min(b.w, b.d) * 0.7, height: 0.25, depth: 2 }, scene);
        if (Math.abs(dx) > Math.abs(dz)) {
          aw.rotation.y = Math.PI / 2;
          aw.position.set(b.x + Math.sign(dx) * (b.w / 2 + 1), 3.2, b.z);
        } else aw.position.set(b.x, 3.2, b.z + Math.sign(dz || 1) * (b.d / 2 + 1));
        aw.bakeCurrentTransformIntoVertices();
        colorize(aw, hex(rng.pick(["#e74c3c", "#27ae60", "#2980b9", "#f39c12", "#8e44ad"])));
        pushGroup(`${chunkOf(b)}|trim`, aw);
      }
    }
  }

  for (const [key, meshes] of groups) {
    const [chunk, kind] = key.split("|");
    const merged = Mesh.MergeMeshes(meshes, true, true)!;
    merged.name = `bld-${chunk}-${kind}`;
    merged.material =
      kind === "roof" ? roofMat : kind === "flat" ? flatRoofMat : kind === "trim" ? trimMat : facadeMats.get(kind as T.FacadeKind)!;
    merged.parent = root;
    merged.freezeWorldMatrix();
    casters.push(merged);
    receivers.push(merged);
  }

  // Station signage and fire station doors.
  for (const st of city.stations) {
    const b = city.buildings[st.building];
    const front = b.z - b.d / 2 - 0.08;
    const label = st.role === "police" ? "POLICE" : st.role === "fire" ? "FIRE STATION" : "HOSPITAL";
    const bg = st.role === "police" ? "#1f4fd1" : st.role === "fire" ? "#c0392b" : "#17a05d";
    const sign = MeshBuilder.CreatePlane(`sign-${st.role}`, { width: 16, height: 3 }, scene);
    sign.position.set(b.x, b.h - 2.6, front);
    const sm = mat(scene, `sign-${st.role}-mat`, "#ffffff", { tex: T.signTexture(scene, label, bg) });
    sm.emissiveColor = new Color3(0.35, 0.35, 0.35);
    sign.material = sm;
    if (st.role === "fire") {
      const doorMat = mat(scene, "fire-door", "#b3261e", { spec: 0.3 });
      for (let k = -1; k <= 1; k++) {
        const door = MeshBuilder.CreatePlane(`firedoor${k}`, { width: 7, height: 6 }, scene);
        door.position.set(b.x + k * 10 + 10, 3.1, front - 0.02);
        door.material = doorMat;
      }
    }
    if (st.role === "medic") {
      const crossMat = mat(scene, "cross", "#17a05d", { emissive: new Color3(0.05, 0.35, 0.18) });
      for (const [w, h] of [[4, 1.3], [1.3, 4]]) {
        const c = MeshBuilder.CreatePlane("cross", { width: w, height: h }, scene);
        c.position.set(b.x - 22, b.h - 6, front - 0.03);
        c.material = crossMat;
      }
    }
    const entrance = MeshBuilder.CreatePlane(`entrance-${st.role}`, { width: 4, height: 3 }, scene);
    entrance.position.set(st.entrance.x, 1.5, front - 0.03);
    entrance.material = mat(scene, `entrance-mat-${st.role}`, "#2b3640", { spec: 0.6 });
  }

  // ---------- Props ----------
  const trunk = MeshBuilder.CreateCylinder("trunk", { height: 3.2, diameterTop: 0.32, diameterBottom: 0.5, tessellation: 7 }, scene);
  trunk.position.y = 1.6;
  trunk.bakeCurrentTransformIntoVertices();
  trunk.material = mat(scene, "bark", "#6b4a32");
  const crownRound = MeshBuilder.CreateIcoSphere("crown0", { radius: 2.6, subdivisions: 2, flat: true }, scene);
  crownRound.position.y = 4.8;
  crownRound.scaling.y = 0.9;
  crownRound.bakeCurrentTransformIntoVertices();
  const crownPine = MeshBuilder.CreateCylinder("crown1", { height: 7, diameterTop: 0, diameterBottom: 4.4, tessellation: 8 }, scene);
  crownPine.position.y = 5.6;
  crownPine.bakeCurrentTransformIntoVertices();
  const crownBushy = MeshBuilder.CreateIcoSphere("crown2", { radius: 2.2, subdivisions: 1, flat: true }, scene);
  crownBushy.position.y = 4.2;
  crownBushy.scaling.set(1.2, 1, 1.2);
  crownBushy.bakeCurrentTransformIntoVertices();
  const leafMat = mat(scene, "leaves", "#ffffff");
  const crowns = [crownRound, crownPine, crownBushy];
  for (const c of crowns) c.material = leafMat;
  const trunkBatch = new InstanceBatch(trunk);
  const crownBatches = crowns.map((c) => new InstanceBatch(c, true));
  const leafColors = ["#4f9a3a", "#3f8a35", "#6aae3e", "#2f7a3a", "#88b83c"].map(hex);
  for (const t of city.trees) {
    const rot = rng.range(0, Math.PI * 2);
    trunkBatch.add(t.x, 0, t.z, rot, t.s);
    const col = t.kind === 1 ? hex("#2e6b35") : rng.pick(leafColors);
    crownBatches[t.kind].add(t.x, 0, t.z, rot, t.s, t.s, t.s, col);
  }
  trunkBatch.commit();
  crownBatches.forEach((b) => b.commit());
  casters.push(trunk, ...crowns);

  const pole = MeshBuilder.CreateCylinder("lamp-pole", { height: 7, diameter: 0.18, tessellation: 6 }, scene);
  pole.position.y = 3.5;
  const arm = MeshBuilder.CreateBox("lamp-arm", { width: 0.1, height: 0.1, depth: 1.6 }, scene);
  arm.position.set(0, 6.95, -0.7);
  const lampPole = Mesh.MergeMeshes([pole, arm], true)!;
  lampPole.name = "lamp-poles";
  lampPole.material = mat(scene, "metal", "#4c535a", { spec: 0.3 });
  const lampHead = MeshBuilder.CreateBox("lamp-head", { width: 0.5, height: 0.18, depth: 0.9 }, scene);
  lampHead.position.set(0, 6.85, -1.35);
  lampHead.bakeCurrentTransformIntoVertices();
  const lampMat = mat(scene, "lamp-light", "#fff3d6");
  lampHead.material = lampMat;
  const hydrant = MeshBuilder.CreateCylinder("hydrant", { height: 0.85, diameterTop: 0.32, diameterBottom: 0.4, tessellation: 10 }, scene);
  hydrant.position.y = 0.42;
  const hcap = MeshBuilder.CreateSphere("hcap", { diameter: 0.36, segments: 6 }, scene);
  hcap.position.y = 0.86;
  const hside = MeshBuilder.CreateCylinder("hside", { height: 0.6, diameter: 0.14, tessellation: 6 }, scene);
  hside.rotation.z = Math.PI / 2;
  hside.position.y = 0.55;
  const hydrantMesh = Mesh.MergeMeshes([hydrant, hcap, hside], true)!;
  hydrantMesh.name = "hydrants";
  hydrantMesh.material = mat(scene, "hydrant-mat", "#d62d20", { spec: 0.4, emissive: new Color3(0.15, 0.02, 0.0) });
  const seat = MeshBuilder.CreateBox("bench-seat", { width: 1.8, height: 0.08, depth: 0.5 }, scene);
  seat.position.y = 0.45;
  const back = MeshBuilder.CreateBox("bench-back", { width: 1.8, height: 0.45, depth: 0.08 }, scene);
  back.position.set(0, 0.75, 0.23);
  const legs = MeshBuilder.CreateBox("bench-legs", { width: 1.6, height: 0.45, depth: 0.4 }, scene);
  legs.position.y = 0.22;
  const bench = Mesh.MergeMeshes([seat, back, legs], true)!;
  bench.name = "benches";
  bench.material = mat(scene, "bench-mat", "#8a5a33");
  const bush = MeshBuilder.CreateIcoSphere("bush", { radius: 1, subdivisions: 1, flat: true }, scene);
  bush.scaling.y = 0.7;
  bush.position.y = 0.5;
  bush.bakeCurrentTransformIntoVertices();
  bush.material = mat(scene, "bush-mat", "#4c8f3a");
  const container = MeshBuilder.CreateBox("container", { width: 12.2, height: 2.6, depth: 2.5 }, scene);
  container.position.y = 1.3;
  container.bakeCurrentTransformIntoVertices();
  container.material = mat(scene, "container-mat", "#ffffff", { tex: T.containerTexture(scene) });

  const poleB = new InstanceBatch(lampPole);
  const headB = new InstanceBatch(lampHead);
  const hydB = new InstanceBatch(hydrantMesh);
  const benchB = new InstanceBatch(bench);
  const bushB = new InstanceBatch(bush);
  const contB = new InstanceBatch(container, true);
  for (const p of city.props) {
    switch (p.kind) {
      case "lamp":
        poleB.add(p.x, 0, p.z, p.rot + Math.PI);
        headB.add(p.x, 0, p.z, p.rot + Math.PI);
        break;
      case "hydrant":
        hydB.add(p.x, 0.16, p.z, p.rot);
        break;
      case "bench":
        benchB.add(p.x, 0.17, p.z, p.rot);
        break;
      case "bush":
        bushB.add(p.x, 0.17, p.z, rng.range(0, 6), rng.range(0.8, 1.4));
        break;
      case "container":
        for (let s = 0; s < (p.stack ?? 1); s++) {
          contB.add(p.x, 0.17 + s * 2.6, p.z, 0, 1, 1, 1, hex(CONTAINER_COLORS[(p.color + s) % CONTAINER_COLORS.length]));
        }
        break;
    }
  }
  for (const b of [poleB, headB, hydB, benchB, bushB, contB]) b.commit();
  casters.push(lampPole, container, bench);

  // Quay bollards.
  const bollard = MeshBuilder.CreateCylinder("bollard", { height: 0.9, diameter: 0.35, tessellation: 8 }, scene);
  bollard.position.y = 0.45;
  bollard.bakeCurrentTransformIntoVertices();
  bollard.material = mat(scene, "bollard-mat", "#f0c419");
  const bolB = new InstanceBatch(bollard);
  for (let x = WORLD_MIN_X + 2; x < WORLD_MAX_X; x += 4) bolB.add(x, 0, WATER_Z + 0.6);
  bolB.commit();

  // ---------- Traffic signals ----------
  const sigPole = MeshBuilder.CreateCylinder("sig-pole", { height: 4.6, diameter: 0.16, tessellation: 6 }, scene);
  sigPole.position.y = 2.3;
  const sigHead = MeshBuilder.CreateBox("sig-head", { width: 0.42, height: 1.1, depth: 0.32 }, scene);
  sigHead.position.set(0, 4.2, 0);
  const sigMesh = Mesh.MergeMeshes([sigPole, sigHead], true)!;
  sigMesh.name = "signals";
  sigMesh.material = mat(scene, "sig-mat", "#2a2d30");
  const sigBatch = new InstanceBatch(sigMesh);
  const lampOffsets = { red: 0.33, yellow: 0, green: -0.33 } as const;
  const makeLamp = (group: string, color: "red" | "yellow" | "green") => {
    const m = MeshBuilder.CreateSphere(`sig-${group}-${color}`, { diameter: 0.24, segments: 6 }, scene);
    m.position.set(0, 4.2 + lampOffsets[color], -0.17);
    m.bakeCurrentTransformIntoVertices();
    const mm = mat(scene, `sig-${group}-${color}-mat`, "#111111");
    mm.disableLighting = true;
    m.material = mm;
    return { mesh: m, mat: mm, batch: new InstanceBatch(m) };
  };
  const lamps = {
    ns: { red: makeLamp("ns", "red"), yellow: makeLamp("ns", "yellow"), green: makeLamp("ns", "green") },
    ew: { red: makeLamp("ew", "red"), yellow: makeLamp("ew", "yellow"), green: makeLamp("ew", "green") },
  };
  const c = ROAD_W / 2 + 0.9;
  for (const n of city.nodes) {
    if (n.neighbors.length < 3) continue;
    // Each pole faces the traffic approaching from one side.
    const poles: [number, number, number, "ns" | "ew"][] = [
      [-c, -c, Math.PI, "ns"],
      [c, c, 0, "ns"],
      [c, -c, Math.PI / 2, "ew"],
      [-c, c, -Math.PI / 2, "ew"],
    ];
    for (const [dx, dz, rot, g] of poles) {
      sigBatch.add(n.x + dx, 0, n.z + dz, rot + Math.PI);
      for (const col of ["red", "yellow", "green"] as const) lamps[g][col].batch.add(n.x + dx, 0, n.z + dz, rot + Math.PI);
    }
  }
  sigBatch.commit();
  for (const g of ["ns", "ew"] as const) for (const col of ["red", "yellow", "green"] as const) lamps[g][col].batch.commit();

  const signalColors = { red: hex("#ff2a1a"), yellow: hex("#ffb300"), green: hex("#25e05a") };
  const dim = new Color3(0.06, 0.06, 0.06);

  let waterT = 0;
  return {
    shadowCasters: casters,
    receivers,
    hydrantMeshes: [hydrantMesh],
    setNight(f: number) {
      for (const m of facadeMats.values()) m.emissiveColor = new Color3(f, f, f).scale(0.95);
      lampMat.emissiveColor = hex("#ffe2a8").scale(0.15 + f * 1.6);
    },
    setSignals(ns, ew) {
      for (const col of ["red", "yellow", "green"] as const) {
        lamps.ns[col].mat.emissiveColor = col === ns ? signalColors[col].scale(1.6) : dim;
        lamps.ew[col].mat.emissiveColor = col === ew ? signalColors[col].scale(1.6) : dim;
      }
    },
    update(dt: number) {
      waterT += dt;
      waterBump.uOffset = waterT * 0.01;
      waterBump.vOffset = waterT * 0.006;
      pondBump.uOffset = waterT * 0.02;
    },
  };
}

/** Pitched roof prism with explicit flat normals. */
function gableRoof(scene: Scene, b: Building, color: Color3): Mesh {
  const alongX = b.w >= b.d;
  const L = (alongX ? b.w : b.d) / 2 + 0.4;
  const W = (alongX ? b.d : b.w) / 2 + 0.5;
  const rh = Math.min(b.w, b.d) * 0.32;
  const positions: number[] = [];
  const normals: number[] = [];
  const uvs: number[] = [];
  const indices: number[] = [];
  const quad = (pts: number[][], n: number[]) => {
    const base = positions.length / 3;
    for (const p of pts) {
      positions.push(...p);
      normals.push(...n);
      uvs.push(p[0] / 3, (p[1] + p[2]) / 3);
    }
    if (pts.length === 4) indices.push(base, base + 1, base + 2, base, base + 2, base + 3);
    else indices.push(base, base + 1, base + 2);
  };
  const sl = Math.hypot(W, rh);
  quad([[-L, 0, -W], [L, 0, -W], [L, rh, 0], [-L, rh, 0]], [0, W / sl, -rh / sl]);
  quad([[L, 0, W], [-L, 0, W], [-L, rh, 0], [L, rh, 0]], [0, W / sl, rh / sl]);
  quad([[-L, 0, W], [-L, 0, -W], [-L, rh, 0]], [-1, 0, 0]);
  quad([[L, 0, -W], [L, 0, W], [L, rh, 0]], [1, 0, 0]);
  const vd = new VertexData();
  vd.positions = positions;
  vd.normals = normals;
  vd.uvs = uvs;
  vd.indices = indices;
  const mesh = new Mesh(`roof${b.id}`, scene);
  vd.applyToMesh(mesh, true);
  if (!alongX) mesh.rotation.y = Math.PI / 2;
  mesh.position.set(b.x, b.h, b.z);
  mesh.bakeCurrentTransformIntoVertices();
  colorize(mesh, color);
  return mesh;
}
