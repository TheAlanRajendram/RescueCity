import type { CollisionWorld } from "./collision";
import { clamp } from "../core/math";

export interface CarSpec {
  length: number;
  width: number;
  height: number;
  mass: number;
  /** m/s */
  maxSpeed: number;
  accel: number;
  brake: number;
  reverseMax: number;
  wheelBase: number;
  maxSteer: number;
  grip: number;
}

export interface CarControls {
  throttle: number;
  brake: number;
  steer: number;
  handbrake: boolean;
}

export const NO_CONTROLS: CarControls = { throttle: 0, brake: 0, steer: 0, handbrake: false };

const RESTITUTION = 0.25;

/** Arcade top-down car model (bicycle steering + lateral grip) on a flat world. */
export class CarBody {
  x: number;
  z: number;
  heading: number;
  vx = 0;
  vz = 0;
  yawRate = 0;
  steerAngle = 0;
  /** Largest impact speed (m/s) registered during the last step. */
  impact = 0;
  impactX = 0;
  impactZ = 0;
  /** Smoothed longitudinal/lateral acceleration for body roll visuals. */
  accelLong = 0;
  accelLat = 0;
  /** Multiplier for tire grip, used for flat tyres (spike strips). */
  tireHealth = 1;
  frozen = false;

  constructor(
    public spec: CarSpec,
    x: number,
    z: number,
    heading: number,
  ) {
    this.x = x;
    this.z = z;
    this.heading = heading;
  }

  get forwardX() {
    return Math.sin(this.heading);
  }
  get forwardZ() {
    return Math.cos(this.heading);
  }

  /** Signed forward speed in m/s. */
  get speed() {
    return this.vx * this.forwardX + this.vz * this.forwardZ;
  }

  get radius() {
    return Math.hypot(this.spec.length, this.spec.width) / 2;
  }

  step(dt: number, c: CarControls) {
    this.impact = 0;
    if (this.frozen) {
      this.vx = this.vz = this.yawRate = 0;
      return;
    }
    const s = this.spec;
    let fx = Math.sin(this.heading);
    let fz = Math.cos(this.heading);
    const rx = fz;
    const rz = -fx;
    let vf = this.vx * fx + this.vz * fz;
    let vr = this.vx * rx + this.vz * rz;
    const before = vf;

    const maxSpeed = s.maxSpeed * (0.45 + 0.55 * this.tireHealth);
    if (c.throttle > 0.01) {
      if (vf < -0.5) vf = Math.min(0, vf + s.brake * c.throttle * dt);
      else vf += s.accel * c.throttle * Math.max(0, 1 - (vf / maxSpeed) ** 2) * dt;
    }
    if (c.brake > 0.01) {
      if (vf > 0.5) vf = Math.max(0, vf - s.brake * c.brake * dt);
      else vf = Math.max(-s.reverseMax, vf - s.accel * 0.6 * c.brake * dt);
    }
    if (c.handbrake) vf -= Math.sign(vf) * Math.min(Math.abs(vf), 6 * dt);

    // Rolling resistance and air drag.
    const rolling = c.throttle < 0.01 && c.brake < 0.01 ? 1.4 : 0.3;
    vf -= Math.sign(vf) * Math.min(Math.abs(vf), (rolling + Math.abs(vf) * 0.04) * dt);

    const speedFactor = 1 / (1 + Math.abs(vf) * 0.045);
    const targetSteer = clamp(c.steer, -1, 1) * s.maxSteer * speedFactor;
    this.steerAngle += (targetSteer - this.steerAngle) * Math.min(1, dt * 8);

    const targetYaw = (vf * Math.tan(this.steerAngle)) / s.wheelBase;
    this.yawRate += (targetYaw - this.yawRate) * Math.min(1, dt * (c.handbrake ? 5 : 12));
    this.heading += this.yawRate * dt;

    const grip = (c.handbrake ? 1.3 : s.grip) * (0.35 + 0.65 * this.tireHealth);
    vr *= Math.exp(-grip * dt);

    fx = Math.sin(this.heading);
    fz = Math.cos(this.heading);
    this.vx = fx * vf + fz * vr;
    this.vz = fz * vf - fx * vr;
    this.x += this.vx * dt;
    this.z += this.vz * dt;

    const k = Math.min(1, dt * 6);
    this.accelLong += ((vf - before) / Math.max(dt, 1e-4) - this.accelLong) * k;
    this.accelLat += (vf * this.yawRate - this.accelLat) * k;
  }

  /** World-space centers of the collision circles along the car's axis. */
  circleCenters(): { x: number; z: number; r: number }[] {
    const r = this.spec.width / 2;
    const off = this.spec.length / 2 - r;
    const fx = this.forwardX;
    const fz = this.forwardZ;
    return [
      { x: this.x + fx * off, z: this.z + fz * off, r },
      { x: this.x, z: this.z, r },
      { x: this.x - fx * off, z: this.z - fz * off, r },
    ];
  }

  resolveStatic(world: CollisionWorld) {
    for (const c of this.circleCenters()) {
      const p = { x: c.x, z: c.z };
      const contact = world.resolveCircle(p, c.r, 0.3);
      if (!contact) continue;
      this.x += p.x - c.x;
      this.z += p.z - c.z;
      const vn = this.vx * contact.nx + this.vz * contact.nz;
      if (vn < 0) {
        this.vx -= contact.nx * vn * (1 + RESTITUTION);
        this.vz -= contact.nz * vn * (1 + RESTITUTION);
        this.vx *= 0.92;
        this.vz *= 0.92;
        this.yawRate *= 0.6;
        this.registerImpact(-vn, c.x - contact.nx * c.r, c.z - contact.nz * c.r);
      }
    }
  }

  registerImpact(strength: number, x: number, z: number) {
    if (strength > this.impact) {
      this.impact = strength;
      this.impactX = x;
      this.impactZ = z;
    }
  }
}

/** Resolves overlap between two cars. Returns the relative impact speed, or 0. */
export function resolveCarPair(a: CarBody, b: CarBody): number {
  const dx0 = a.x - b.x;
  const dz0 = a.z - b.z;
  const maxR = a.radius + b.radius;
  if (dx0 * dx0 + dz0 * dz0 > maxR * maxR) return 0;
  let best: { nx: number; nz: number; depth: number; x: number; z: number } | null = null;
  for (const ca of a.circleCenters()) {
    for (const cb of b.circleCenters()) {
      const dx = ca.x - cb.x;
      const dz = ca.z - cb.z;
      const d2 = dx * dx + dz * dz;
      const rr = ca.r + cb.r;
      if (d2 >= rr * rr) continue;
      const d = Math.sqrt(d2) || 1e-4;
      const depth = rr - d;
      if (!best || depth > best.depth) best = { nx: dx / d, nz: dz / d, depth, x: (ca.x + cb.x) / 2, z: (ca.z + cb.z) / 2 };
    }
  }
  if (!best) return 0;
  const ima = a.frozen ? 0 : 1 / a.spec.mass;
  const imb = b.frozen ? 0 : 1 / b.spec.mass;
  const sum = ima + imb;
  if (sum === 0) return 0;
  a.x += best.nx * best.depth * (ima / sum);
  a.z += best.nz * best.depth * (ima / sum);
  b.x -= best.nx * best.depth * (imb / sum);
  b.z -= best.nz * best.depth * (imb / sum);
  const rvx = a.vx - b.vx;
  const rvz = a.vz - b.vz;
  const vn = rvx * best.nx + rvz * best.nz;
  if (vn >= 0) return 0;
  const j = (-(1 + RESTITUTION) * vn) / sum;
  a.vx += best.nx * j * ima;
  a.vz += best.nz * j * ima;
  b.vx -= best.nx * j * imb;
  b.vz -= best.nz * j * imb;
  a.registerImpact(-vn, best.x, best.z);
  b.registerImpact(-vn, best.x, best.z);
  return -vn;
}
