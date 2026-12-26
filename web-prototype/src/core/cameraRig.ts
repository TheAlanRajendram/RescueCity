import { FreeCamera, Vector3, type Scene } from "@babylonjs/core";
import type { CollisionWorld } from "../physics/collision";
import { clamp, damp, dampAngle, wrapAngle } from "./math";

export type CameraMode = "foot" | "vehicle" | "ladder";

/** Third-person camera that chases vehicles and orbits the player on foot. */
export class CameraRig {
  readonly camera: FreeCamera;
  yaw = 0;
  pitch = 0.32;
  private lookTimer = 0;
  private dist = 6;
  private pos = new Vector3();
  private target = new Vector3();
  private fov = 0.85;
  behind = false;

  constructor(
    scene: Scene,
    private world: CollisionWorld,
  ) {
    this.camera = new FreeCamera("cam", new Vector3(0, 10, -10), scene);
    this.camera.inputs.clear();
    this.camera.minZ = 0.3;
    this.camera.maxZ = 3200;
    this.camera.fov = this.fov;
  }

  snap(x: number, z: number, heading: number) {
    this.yaw = heading;
    this.pos.set(x - Math.sin(heading) * 7, 4, z - Math.cos(heading) * 7);
    this.target.set(x, 1.5, z);
  }

  /**
   * @param look mouse/stick delta (radians)
   * @param focus point to look at
   * @param heading vehicle heading (for chase mode)
   */
  update(dt: number, mode: CameraMode, look: { x: number; y: number }, hasLook: boolean, focus: Vector3, heading: number, speed: number, size: number) {
    this.yaw = wrapAngle(this.yaw + look.x);
    this.pitch = clamp(this.pitch + look.y, -0.25, 1.2);
    if (hasLook) this.lookTimer = 1.6;
    this.lookTimer -= dt;

    let wantDist: number;
    let height: number;
    if (mode === "vehicle") {
      // Auto-recentre behind the vehicle when the player isn't looking around.
      if (this.lookTimer <= 0 && Math.abs(speed) > 1) {
        const behindHeading = speed < -2 ? heading + Math.PI : heading;
        this.yaw = dampAngle(this.yaw, behindHeading, 2.5, dt);
        this.pitch = damp(this.pitch, 0.22, 2, dt);
      }
      wantDist = size * 1.05 + 4.5 + Math.min(Math.abs(speed), 40) * 0.06;
      height = 1.2 + size * 0.15;
    } else if (mode === "ladder") {
      wantDist = 16;
      height = 3;
    } else {
      wantDist = 4.6;
      height = 1.55;
    }
    const yaw = this.behind ? this.yaw + Math.PI : this.yaw;
    this.dist = damp(this.dist, wantDist, 4, dt);
    const tx = focus.x;
    const ty = focus.y + height;
    const tz = focus.z;
    const cp = Math.cos(this.pitch);
    let dx = -Math.sin(yaw) * cp * this.dist;
    let dz = -Math.cos(yaw) * cp * this.dist;
    let dy = Math.sin(this.pitch) * this.dist + 0.6;
    // Pull the camera in front of walls between it and the target.
    const frac = this.world.segmentBlocked(tx, tz, tx + dx, tz + dz, ty + dy * 0.5);
    if (frac < 1) {
      const f = Math.max(0.15, frac - 0.08);
      dx *= f;
      dz *= f;
      dy = Math.max(dy * f, 0.6);
    }
    const desired = new Vector3(tx + dx, Math.max(0.5, ty + dy), tz + dz);
    const k = mode === "vehicle" ? 12 : 16;
    this.pos.x = damp(this.pos.x, desired.x, k, dt);
    this.pos.y = damp(this.pos.y, desired.y, k, dt);
    this.pos.z = damp(this.pos.z, desired.z, k, dt);
    this.target.x = damp(this.target.x, tx, 20, dt);
    this.target.y = damp(this.target.y, ty, 20, dt);
    this.target.z = damp(this.target.z, tz, 20, dt);
    this.camera.position.copyFrom(this.pos);
    this.camera.setTarget(this.target);
    const wantFov = mode === "vehicle" ? 0.85 + clamp(Math.abs(speed) / 45, 0, 1) * 0.22 : 0.85;
    this.fov = damp(this.fov, wantFov, 3, dt);
    this.camera.fov = this.fov;
  }

  /** Horizontal forward direction of the camera (for on-foot movement). */
  get forward(): { x: number; z: number } {
    return { x: Math.sin(this.yaw), z: Math.cos(this.yaw) };
  }
}
