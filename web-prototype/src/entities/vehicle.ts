import { Color3, Color4, TransformNode, type InstancedMesh, type Mesh, type Scene } from "@babylonjs/core";
import { CarBody, NO_CONTROLS, type CarControls } from "../physics/carBody";
import { VEHICLE_SPECS, type VehicleModel } from "./vehicleTypes";
import type { VehicleMeshFactory } from "./vehicleMeshes";
import type { Role } from "../core/types";
import { clamp } from "../core/math";
import { ShadowHooks } from "../core/shadowHooks";

let nextId = 1;

export type VehicleTag = "suspect" | "speeder" | "pulledOver" | null;

export class Vehicle {
  readonly id = nextId++;
  readonly body: CarBody;
  readonly root: TransformNode;
  private tilt: TransformNode;
  private instances: InstancedMesh[] = [];
  private shadowCasters: InstancedMesh[] = [];
  private wheels: { mesh: InstancedMesh; front: boolean }[] = [];
  private red?: InstancedMesh;
  private blue?: InstancedMesh;
  private brakeLights?: InstancedMesh;
  private reverseLights?: InstancedMesh;
  private wheelRadius = 0.4;
  private decal?: InstancedMesh;
  private goldDecal?: InstancedMesh;
  ladderPivot?: TransformNode;
  ladderYaw = 0;
  ladderPitch = 0;
  ladderExtend = 0;
  controls: CarControls = { ...NO_CONTROLS };
  sirenOn = false;
  private sirenT = Math.random() * 10;
  driver: "player" | "ai" | "none" = "none";
  tag: VehicleTag = null;
  /** Opaque per-system state (traffic AI). */
  ai: unknown = null;
  /** Prevents despawning (mission vehicles, parked service vehicles). */
  persistent = false;
  private wheelSpin = 0;
  disposed = false;

  constructor(
    scene: Scene,
    factory: VehicleMeshFactory,
    readonly model: VehicleModel,
    x: number,
    z: number,
    heading: number,
    color = "#ffffff",
    readonly role?: Role,
  ) {
    this.body = new CarBody({ ...VEHICLE_SPECS[model] }, x, z, heading);
    this.root = new TransformNode(`veh${this.id}`, scene);
    this.tilt = new TransformNode(`veh${this.id}-tilt`, scene);
    this.tilt.parent = this.root;
    const t = factory.get(model);
    const add = (tpl: Mesh, parent: TransformNode) => {
      const inst = tpl.createInstance(`${tpl.name}-${this.id}`);
      inst.parent = parent;
      inst.position.set(0, 0, 0);
      inst.isPickable = false;
      this.instances.push(inst);
      return inst;
    };
    const bodyInst = add(t.body, this.tilt);
    ShadowHooks.add(bodyInst);
    this.shadowCasters.push(bodyInst);
    const c = Color3.FromHexString(t.civilian ? (t.fixedColor ?? color) : "#ffffff");
    bodyInst.instancedBuffers.color = new Color4(c.r, c.g, c.b, 1);
    add(t.glass, this.tilt);
    const detailInst = add(t.detail, this.tilt);
    ShadowHooks.add(detailInst);
    this.shadowCasters.push(detailInst);
    add(t.lamps, this.tilt);
    if (t.brake) this.brakeLights = add(t.brake, this.tilt);
    if (t.reverse) this.reverseLights = add(t.reverse, this.tilt);
    if (t.decal) this.decal = add(t.decal, this.tilt);
    if (t.goldDecal) {
      this.goldDecal = add(t.goldDecal, this.tilt);
      this.goldDecal.setEnabled(false);
    }
    if (t.lightRed) this.red = add(t.lightRed, this.tilt);
    if (t.lightBlue) this.blue = add(t.lightBlue, this.tilt);
    if (t.ladder) {
      this.ladderPivot = new TransformNode(`ladder${this.id}`, scene);
      this.ladderPivot.parent = this.tilt;
      this.ladderPivot.position.set(0, 2.75, -this.body.spec.length / 2 + 1.0);
      const ladder = add(t.ladder, this.ladderPivot);
      ShadowHooks.add(ladder);
      this.shadowCasters.push(ladder);
    }
    this.wheelRadius = t.wheelRadius;
    for (const slot of t.wheels) {
      const w = add(factory.wheel, this.root);
      w.position.set(slot.x, t.wheelRadius, slot.z);
      w.scaling.setAll(t.wheelRadius * 2);
      w.rotationQuaternion = null;
      this.wheels.push({ mesh: w, front: slot.front });
    }
    this.brakeLights?.setEnabled(false);
    this.reverseLights?.setEnabled(false);
    this.setSirenLights(false);
    this.sync(0);
  }

  get x() {
    return this.body.x;
  }
  get z() {
    return this.body.z;
  }
  get heading() {
    return this.body.heading;
  }
  get speedKmh() {
    return Math.abs(this.body.speed) * 3.6;
  }
  get isService() {
    return this.role !== undefined;
  }

  setGold(on: boolean) {
    if (!this.decal || !this.goldDecal) return;
    this.decal.setEnabled(!on);
    this.goldDecal.setEnabled(on);
  }

  private setSirenLights(red: boolean, blue = red) {
    if (this.red && this.red.isEnabled() !== red) this.red.setEnabled(red);
    if (this.blue && this.blue.isEnabled() !== blue) this.blue.setEnabled(blue);
  }

  /** Brake / reverse lamps follow the controls (off when nobody is driving). */
  private updateLamps() {
    const c = this.controls;
    const v = this.body.speed;
    const driven = this.driver !== "none";
    const braking = driven && ((c.brake > 0.05 && v > -0.3) || (c.handbrake && Math.abs(v) > 0.5) || (c.throttle > 0.05 && v < -0.5));
    const reversing = driven && v < -0.4 && c.brake > 0.05;
    if (this.brakeLights && this.brakeLights.isEnabled() !== braking) this.brakeLights.setEnabled(braking);
    if (this.reverseLights && this.reverseLights.isEnabled() !== reversing) this.reverseLights.setEnabled(reversing);
  }

  /** Copies physics state into the visuals. */
  sync(dt: number) {
    const b = this.body;
    this.root.position.set(b.x, 0, b.z);
    this.root.rotation.y = b.heading;
    const pitch = clamp(b.accelLong * 0.006, -0.045, 0.045);
    const roll = clamp(b.accelLat * 0.008, -0.06, 0.06);
    this.tilt.rotation.x += (pitch - this.tilt.rotation.x) * Math.min(1, dt * 6);
    this.tilt.rotation.z += (roll - this.tilt.rotation.z) * Math.min(1, dt * 6);
    this.tilt.position.y = Math.abs(this.tilt.rotation.z) * 0.3;
    this.wheelSpin = (this.wheelSpin + (b.speed / this.wheelRadius) * dt) % (Math.PI * 2);
    for (const w of this.wheels) {
      w.mesh.rotation.x = this.wheelSpin;
      w.mesh.rotation.y = w.front ? b.steerAngle : 0;
    }
    this.updateLamps();
    if (this.red || this.blue) {
      if (this.sirenOn) {
        this.sirenT += dt;
        // Double-flash pattern: red twice, blue twice, then both together.
        const p = (this.sirenT % 0.9) / 0.9;
        const red = (p < 0.08 || (p > 0.13 && p < 0.21)) || (p > 0.78 && p < 0.86);
        const blue = (p > 0.39 && p < 0.47) || (p > 0.52 && p < 0.6) || (p > 0.78 && p < 0.86);
        this.setSirenLights(red, blue);
      } else this.setSirenLights(false);
    }
    if (this.ladderPivot) {
      this.ladderPivot.rotation.y = this.ladderYaw;
      this.ladderPivot.rotation.x = -this.ladderPitch;
      this.ladderPivot.scaling.z = 1 + this.ladderExtend * 2.2;
    }
  }

  /** World position of the ladder tip. */
  ladderTip(): { x: number; y: number; z: number } {
    const len = 6.4 * (1 + this.ladderExtend * 2.2);
    const yaw = this.body.heading + this.ladderYaw;
    const horiz = Math.cos(this.ladderPitch) * len;
    const baseZ = -this.body.spec.length / 2 + 1.0;
    const bx = this.body.x + Math.sin(this.body.heading) * baseZ;
    const bz = this.body.z + Math.cos(this.body.heading) * baseZ;
    return { x: bx + Math.sin(yaw) * horiz, y: 2.75 + Math.sin(this.ladderPitch) * len, z: bz + Math.cos(yaw) * horiz };
  }

  dispose() {
    if (this.disposed) return;
    this.disposed = true;
    for (const m of this.shadowCasters) ShadowHooks.remove(m);
    for (const i of this.instances) i.dispose();
    this.ladderPivot?.dispose();
    this.tilt.dispose();
    this.root.dispose();
  }
}
