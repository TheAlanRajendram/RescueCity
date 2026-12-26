import { Character, randomLook, uniformLook, type CharacterFactory, type Look } from "./character";
import type { Vehicle } from "./vehicle";
import type { Input } from "../core/input";
import type { CollisionWorld } from "../physics/collision";
import type { Role } from "../core/types";
import { Rng } from "../core/rng";
import { clamp, dampAngle } from "../core/math";
import type { Scene } from "@babylonjs/core";

const WALK = 3.2;
const RUN = 7.2;
const GRAVITY = 18;

/** The player: walks around on foot or drives a service vehicle. */
export class Player {
  readonly character: Character;
  vehicle: Vehicle | null = null;
  role: Role = "police";
  private baseLook: Look;
  private vy = 0;
  private grounded = true;
  /** When true the player is aiming the hose (faces the camera direction). */
  aiming = false;
  /** Optional leash (hose length) that limits how far the player may walk. */
  leash: { x: number; z: number; length: number } | null = null;
  /** Characters following the player (rescued child, etc.). */
  frozen = false;

  constructor(
    scene: Scene,
    factory: CharacterFactory,
    private world: CollisionWorld,
  ) {
    this.baseLook = { ...randomLook(new Rng(99)), skin: "#e0ac84", hair: "#3a2a1a", scale: 1 };
    this.character = new Character(scene, factory, uniformLook(this.role, this.baseLook));
  }

  get x() {
    return this.vehicle ? this.vehicle.x : this.character.x;
  }
  get z() {
    return this.vehicle ? this.vehicle.z : this.character.z;
  }
  get heading() {
    return this.vehicle ? this.vehicle.heading : this.character.heading;
  }
  get onFoot() {
    return !this.vehicle;
  }

  setRole(role: Role) {
    this.role = role;
    this.character.setLook(uniformLook(role, this.baseLook));
  }

  teleport(x: number, z: number, heading: number) {
    this.character.x = x;
    this.character.z = z;
    this.character.y = 0.16;
    this.character.heading = heading;
  }

  enter(v: Vehicle) {
    this.vehicle = v;
    v.driver = "player";
    v.persistent = true;
    this.character.setVisible(false);
    if (v.role) this.setRole(v.role);
    this.aiming = false;
  }

  /** Leaves the vehicle on the driver side (or passenger side if blocked). */
  exit(): boolean {
    const v = this.vehicle;
    if (!v) return false;
    const b = v.body;
    const rx = Math.cos(b.heading);
    const rz = -Math.sin(b.heading);
    const off = b.spec.width / 2 + 0.7;
    for (const side of [-1, 1]) {
      const px = b.x + rx * off * side + b.forwardX * 0.6;
      const pz = b.z + rz * off * side + b.forwardZ * 0.6;
      const p = { x: px, z: pz };
      const c = this.world.resolveCircle(p, 0.35, 0.5);
      if (!c || c.depth < 0.2) {
        this.vehicle = null;
        v.driver = "none";
        v.controls = { throttle: 0, brake: 1, steer: 0, handbrake: true };
        this.teleport(p.x, p.z, b.heading + (side * Math.PI) / 2);
        this.character.setVisible(true);
        return true;
      }
    }
    return false;
  }

  updateVehicle(input: Input) {
    const v = this.vehicle!;
    v.controls = {
      throttle: input.throttle,
      brake: input.brake,
      steer: input.steer,
      handbrake: input.isDown("handbrake"),
    };
    if (input.pressed("siren") && v.isService) v.sirenOn = !v.sirenOn;
  }

  updateFoot(dt: number, input: Input, camForward: { x: number; z: number }, vehicles: Vehicle[]) {
    const ch = this.character;
    if (this.frozen) {
      ch.speed = 0;
      ch.sync(dt);
      return;
    }
    const m = input.move;
    const run = input.isDown("sprint") && !this.aiming;
    const fx = camForward.x;
    const fz = camForward.z;
    // Right vector of the camera.
    const rx = fz;
    const rz = -fx;
    let dx = fx * m.y + rx * m.x;
    let dz = fz * m.y + rz * m.x;
    const len = Math.hypot(dx, dz);
    const mag = clamp(len, 0, 1);
    if (len > 0.01) {
      dx /= len;
      dz /= len;
    }
    const speed = (run ? RUN : WALK) * (this.aiming ? 0.6 : 1) * mag;
    ch.x += dx * speed * dt;
    ch.z += dz * speed * dt;
    if (this.aiming) ch.heading = dampAngle(ch.heading, Math.atan2(fx, fz), 14, dt);
    else if (mag > 0.05) ch.heading = dampAngle(ch.heading, Math.atan2(dx, dz), 12, dt);
    ch.speed = speed;

    // Jump.
    if (this.grounded && input.pressed("handbrake") && !this.aiming) {
      this.vy = 6.2;
      this.grounded = false;
    }
    this.vy -= GRAVITY * dt;
    ch.y += this.vy * dt;
    const ground = 0.16;
    if (ch.y <= ground) {
      ch.y = ground;
      this.vy = 0;
      this.grounded = true;
    }

    // Collide with the world and vehicles.
    const p = { x: ch.x, z: ch.z };
    this.world.resolveCircle(p, 0.35, ch.y + 0.2);
    for (const v of vehicles) {
      for (const c of v.body.circleCenters()) {
        const ex = p.x - c.x;
        const ez = p.z - c.z;
        const rr = c.r + 0.35;
        const e2 = ex * ex + ez * ez;
        if (e2 < rr * rr) {
          const e = Math.sqrt(e2) || 1;
          p.x += (ex / e) * (rr - e);
          p.z += (ez / e) * (rr - e);
        }
      }
    }
    if (this.leash) {
      const lx = p.x - this.leash.x;
      const lz = p.z - this.leash.z;
      const d = Math.hypot(lx, lz);
      if (d > this.leash.length) {
        p.x = this.leash.x + (lx / d) * this.leash.length;
        p.z = this.leash.z + (lz / d) * this.leash.length;
      }
    }
    ch.x = p.x;
    ch.z = p.z;
    ch.pose = this.aiming ? "spray" : "auto";
    ch.sync(dt);
  }
}
