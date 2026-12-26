import { Color3, Color4, Mesh, MeshBuilder, StandardMaterial, TransformNode, type InstancedMesh, type Scene } from "@babylonjs/core";
import { taperedBox } from "./vehicleMeshes";
import type { Role } from "../core/types";
import { Rng } from "../core/rng";
import { ShadowHooks } from "../core/shadowHooks";

export type HatKind = "hair" | "cap" | "helmet" | "none";

export interface Look {
  skin: string;
  hair: string;
  shirt: string;
  pants: string;
  hat: HatKind;
  hatColor: string;
  scale?: number;
}

export type Pose = "auto" | "handsUp" | "spray" | "sit" | "wave" | "lie" | "dive";

export const UNIFORMS: Record<Role, Omit<Look, "skin" | "hair">> = {
  police: { shirt: "#24427f", pants: "#1b2433", hat: "cap", hatColor: "#14213f" },
  fire: { shirt: "#d2a62c", pants: "#b88f24", hat: "helmet", hatColor: "#c62d1f" },
  medic: { shirt: "#1f9e5c", pants: "#1d4d34", hat: "hair", hatColor: "#3a2a1a" },
};

const SKINS = ["#f1c8a5", "#e0ac84", "#c68863", "#8d5a3b", "#5e3b26", "#f5d6bd"];
const HAIRS = ["#2b1d12", "#5a3a1e", "#c99a4a", "#1a1a1a", "#8a4b2a", "#d9c27a"];
const SHIRTS = ["#e74c3c", "#3498db", "#2ecc71", "#f1c40f", "#9b59b6", "#ecf0f1", "#e67e22", "#1abc9c", "#ff7eb6"];
const PANTS = ["#2c3e50", "#34495e", "#5d4037", "#1f3a5f", "#555555", "#7f8c8d"];

export function randomLook(rng: Rng, child = false): Look {
  return {
    skin: rng.pick(SKINS),
    hair: rng.pick(HAIRS),
    shirt: rng.pick(SHIRTS),
    pants: rng.pick(PANTS),
    hat: rng.chance(0.15) ? "cap" : "hair",
    hatColor: rng.pick(SHIRTS),
    scale: child ? 0.68 : rng.range(0.92, 1.06),
  };
}

export function uniformLook(role: Role, base: Look): Look {
  return { ...base, ...UNIFORMS[role], hatColor: role === "medic" ? base.hair : UNIFORMS[role].hatColor };
}


/** Template meshes for character body parts (instanced with per-instance color). */
export class CharacterFactory {
  readonly torso: Mesh;
  readonly head: Mesh;
  readonly hair: Mesh;
  readonly helmet: Mesh;
  readonly limb: Mesh;
  readonly templates: Mesh[];

  constructor(scene: Scene) {
    const mat = new StandardMaterial("char-mat", scene);
    mat.diffuseColor = Color3.White();
    mat.specularColor = new Color3(0.08, 0.08, 0.08);
    this.torso = taperedBox(scene, "torso-tpl", 0.42, 0.62, 0.24, 0.5, 0.27, 0);
    this.head = MeshBuilder.CreateSphere("head-tpl", { diameter: 0.3, segments: 10 }, scene);
    this.hair = MeshBuilder.CreateSphere("hair-tpl", { diameter: 0.33, segments: 10, slice: 0.55 }, scene);
    const helmet = MeshBuilder.CreateSphere("helmet-tpl", { diameter: 0.4, segments: 10, slice: 0.55 }, scene);
    const brim = MeshBuilder.CreateCylinder("brim", { diameter: 0.5, height: 0.03, tessellation: 14 }, scene);
    brim.position.y = 0.01;
    brim.bakeCurrentTransformIntoVertices();
    this.helmet = Mesh.MergeMeshes([helmet, brim], true, true)!;
    this.helmet.name = "helmet-tpl";
    this.limb = MeshBuilder.CreateBox("limb-tpl", { width: 1, height: 1, depth: 1 }, scene);
    this.limb.position.y = -0.5;
    this.limb.bakeCurrentTransformIntoVertices();
    this.templates = [this.torso, this.head, this.hair, this.helmet, this.limb];
    for (const t of this.templates) {
      t.material = mat;
      t.registerInstancedBuffer("color", 4);
      t.instancedBuffers.color = new Color4(1, 1, 1, 1);
      t.isVisible = false;
      t.isPickable = false;
    }
  }
}

const col = (h: string) => {
  const c = Color3.FromHexString(h);
  return new Color4(c.r, c.g, c.b, 1);
};

/** Procedurally animated humanoid made of instanced parts. */
export class Character {
  readonly root: TransformNode;
  private hips: TransformNode;
  private torso: InstancedMesh;
  private head: InstancedMesh;
  private hat: InstancedMesh;
  private helmet: InstancedMesh;
  private armL: InstancedMesh;
  private armR: InstancedMesh;
  private legL: InstancedMesh;
  private legR: InstancedMesh;
  private parts: InstancedMesh[];
  x = 0;
  y = 0;
  z = 0;
  heading = 0;
  /** Horizontal speed, drives the walk animation. */
  speed = 0;
  pose: Pose = "auto";
  private phase = Math.random() * 10;
  private t = 0;
  look: Look;

  constructor(
    scene: Scene,
    private factory: CharacterFactory,
    look: Look,
  ) {
    this.look = look;
    this.root = new TransformNode("char", scene);
    this.hips = new TransformNode("hips", scene);
    this.hips.parent = this.root;
    this.hips.position.y = 0.84;
    const inst = (tpl: Mesh, parent: TransformNode) => {
      const i = tpl.createInstance("cp");
      i.parent = parent;
      i.isPickable = false;
      return i;
    };
    this.torso = inst(factory.torso, this.hips);
    this.head = inst(factory.head, this.hips);
    this.head.position.y = 0.8;
    this.hat = inst(factory.hair, this.hips);
    this.hat.position.y = 0.84;
    this.helmet = inst(factory.helmet, this.hips);
    this.helmet.position.y = 0.86;
    this.armL = inst(factory.limb, this.hips);
    this.armR = inst(factory.limb, this.hips);
    this.legL = inst(factory.limb, this.hips);
    this.legR = inst(factory.limb, this.hips);
    this.armL.position.set(-0.3, 0.58, 0);
    this.armR.position.set(0.3, 0.58, 0);
    this.armL.scaling.set(0.12, 0.6, 0.13);
    this.armR.scaling.set(0.12, 0.6, 0.13);
    this.legL.position.set(-0.11, 0.02, 0);
    this.legR.position.set(0.11, 0.02, 0);
    this.legL.scaling.set(0.16, 0.84, 0.17);
    this.legR.scaling.set(0.16, 0.84, 0.17);
    this.parts = [this.torso, this.head, this.hat, this.helmet, this.armL, this.armR, this.legL, this.legR];
    ShadowHooks.add(this.torso);
    ShadowHooks.add(this.legL);
    ShadowHooks.add(this.legR);
    this.setLook(look);
  }

  setLook(look: Look) {
    this.look = look;
    this.torso.instancedBuffers.color = col(look.shirt);
    this.armL.instancedBuffers.color = col(look.shirt);
    this.armR.instancedBuffers.color = col(look.shirt);
    this.legL.instancedBuffers.color = col(look.pants);
    this.legR.instancedBuffers.color = col(look.pants);
    this.head.instancedBuffers.color = col(look.skin);
    this.hat.instancedBuffers.color = col(look.hat === "cap" ? look.hatColor : look.hair);
    this.helmet.instancedBuffers.color = col(look.hatColor);
    this.helmet.setEnabled(look.hat === "helmet");
    this.hat.setEnabled(look.hat !== "helmet" && look.hat !== "none");
    this.hat.scaling.set(1, look.hat === "cap" ? 0.75 : 1, 1);
    const s = look.scale ?? 1;
    this.root.scaling.set(s, s, s);
  }

  setVisible(v: boolean) {
    this.root.setEnabled(v);
  }

  get visible() {
    return this.root.isEnabled();
  }

  sync(dt: number) {
    this.t += dt;
    this.root.position.set(this.x, this.y, this.z);
    this.root.rotation.y = this.heading;
    this.root.rotation.x = 0;
    this.root.rotation.z = 0;
    this.hips.position.y = 0.84;
    this.hips.rotation.x = 0;
    const moving = this.speed > 0.2;
    const k = Math.min(1, this.speed / 5);
    this.phase += dt * (2 + this.speed * 1.6);
    const swing = Math.sin(this.phase);
    let legL = moving ? swing * (0.4 + 0.5 * k) : 0;
    let legR = -legL;
    let armL = moving ? -swing * (0.3 + 0.6 * k) : Math.sin(this.t * 1.5) * 0.03;
    let armR = -armL;
    let armLz = 0.06;
    let armRz = -0.06;
    switch (this.pose) {
      case "handsUp":
        armL = armR = -Math.PI * 0.95;
        armLz = 0.25;
        armRz = -0.25;
        break;
      case "spray":
        armL = armR = -Math.PI / 2.2;
        armLz = -0.2;
        armRz = 0.2;
        break;
      case "wave":
        armR = -Math.PI * 0.9;
        armRz = -0.35 - Math.sin(this.t * 8) * 0.3;
        break;
      case "sit":
        legL = legR = -Math.PI / 2;
        this.hips.position.y = 0.42;
        armL = armR = -0.3;
        break;
      case "lie":
        this.root.rotation.x = -Math.PI / 2;
        this.root.position.y = this.y + 0.3;
        legL = legR = 0;
        armL = armR = 0;
        break;
      case "dive":
        this.root.rotation.z = Math.sin(Math.min(1, this.t * 3) * Math.PI) * 0.5;
        armL = armR = -Math.PI * 0.8;
        break;
    }
    this.legL.rotation.x = legL;
    this.legR.rotation.x = legR;
    this.armL.rotation.x = armL;
    this.armR.rotation.x = armR;
    this.armL.rotation.z = armLz;
    this.armR.rotation.z = armRz;
    if (moving && this.pose === "auto") this.hips.position.y = 0.84 + Math.abs(Math.cos(this.phase)) * 0.04 * k;
  }

  /** Resets animation time (used to restart one-shot poses like dive). */
  restartPose(p: Pose) {
    this.pose = p;
    this.t = 0;
  }

  dispose() {
    ShadowHooks.remove(this.torso);
    ShadowHooks.remove(this.legL);
    ShadowHooks.remove(this.legR);
    for (const p of this.parts) p.dispose();
    this.hips.dispose();
    this.root.dispose();
  }

  get factoryRef() {
    return this.factory;
  }
}
