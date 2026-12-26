import type { InstancedMesh, Scene } from "@babylonjs/core";
import { Vehicle } from "../entities/vehicle";
import { CAR_COLORS, CIVILIAN_MODELS, VEHICLE_SPECS, type VehicleModel } from "../entities/vehicleTypes";
import type { VehicleMeshFactory } from "../entities/vehicleMeshes";
import { LANE_OFFSET, ROAD_W, type City, type RoadNode } from "../world/cityGen";
import { angleDiff, clamp, dist2, type Vec2 } from "../core/math";
import { Rng } from "../core/rng";
import { ShadowHooks } from "../core/shadowHooks";
import {
  BUS_STOP_LANE, SIGNAL_TIMING, busStops, obstacleAlongPath, parkingSlots, pedWalkTime, stoppingSpeed,
  type BusStop, type CurbSpot,
} from "./ambientLogic";
import { BUS_SPEC, busShell } from "./ambientMeshes";

export type SignalColor = "red" | "yellow" | "green";

/** Global synchronized signal cycle: N-S green, yellow, all-red, E-W green, yellow, all-red. */
export class SignalCycle {
  t = 0;
  static readonly GREEN = SIGNAL_TIMING.green;
  static readonly YELLOW = SIGNAL_TIMING.yellow;
  static readonly ALLRED = SIGNAL_TIMING.allRed;
  static readonly CYCLE = 2 * (SignalCycle.GREEN + SignalCycle.YELLOW + SignalCycle.ALLRED);

  update(dt: number) {
    this.t = (this.t + dt) % SignalCycle.CYCLE;
  }

  state(axis: "ns" | "ew"): SignalColor {
    const half = SignalCycle.GREEN + SignalCycle.YELLOW + SignalCycle.ALLRED;
    let t = this.t;
    if (axis === "ew") t = (t + half) % SignalCycle.CYCLE;
    if (t < SignalCycle.GREEN) return "green";
    if (t < SignalCycle.GREEN + SignalCycle.YELLOW) return "yellow";
    return "red";
  }

  /** Seconds pedestrians may still start crossing a road of this axis (0 = don't walk). */
  walkTime(crossedAxis: "ns" | "ew"): number {
    return pedWalkTime(this.t, crossedAxis);
  }
}

export type DriveMode = "traffic" | "flee" | "parked" | "pullover";

export interface AiState {
  mode: DriveMode;
  from: number;
  to: number;
  next: number;
  path: Vec2[];
  pathIndex: number;
  cruise: number;
  yieldTimer: number;
  stuck: number;
  /** Flee mode: how much fight is left; reaches 0 when the suspect gives up. */
  will: number;
  surrendered: boolean;
  slowTimer: number;
  pullTarget?: Vec2;
  /** Smoothed sideways offset from the lane centre (yielding, bus stops, overtaking). */
  lat?: number;
  /** City bus: stops at bus stops. */
  bus?: boolean;
  dwell?: number;
  servedStop?: BusStop | null;
  /** Time spent waiting behind a stationary obstacle, and the remaining overtake time. */
  blocked?: number;
  overtake?: number;
  /** Time spent standing still (for despawning hopeless jams out of sight). */
  wait?: number;
}

const LANE_TRIM = ROAD_W / 2 + 6;
const BUS_COLORS = ["#f2b51b", "#2a7fd4", "#e04b3a", "#2c9a5a"];

export interface TrafficContext {
  player: { x: number; z: number; vehicle: Vehicle | null; heading: number };
  cameraForward: Vec2;
}

/** Spawns and drives civilian traffic, buses, parked cars plus special AI drivers (suspects, speeders). */
export class TrafficSystem {
  readonly vehicles: Vehicle[] = [];
  readonly signals = new SignalCycle();
  private rng = new Rng(4242);
  maxCars = 28;
  /** Parked cars along the curbs. */
  maxParked = 18;
  maxBuses = 3;
  spawnRadius = 240;
  despawnRadius = 330;
  enabled = true;
  /** People on the road that drivers must stop for (filled by the pedestrian system). */
  crossers: readonly Vec2[] = [];
  readonly busStops: BusStop[];
  readonly parkSlots: CurbSpot[];
  /** CPU time of the last update in ms. */
  lastMs = 0;

  private stopByLane = new Map<number, BusStop>();
  private parked = new Map<number, Vehicle>();
  private parkedSet = new Set<Vehicle>();
  private shells = new Map<Vehicle, InstancedMesh>();
  private obstacles: Vec2[] = [];
  private playerObstacle: Vec2 = { x: 0, z: 0 };
  private frame = 0;

  constructor(
    private scene: Scene,
    private factory: VehicleMeshFactory,
    private city: City,
  ) {
    this.busStops = busStops(city);
    for (const s of this.busStops) this.stopByLane.set(s.from * 10000 + s.to, s);
    this.parkSlots = parkingSlots(city, this.busStops);
  }

  private node(id: number): RoadNode {
    return this.city.nodes[id];
  }

  private laneEnds(from: number, to: number) {
    const a = this.node(from);
    const b = this.node(to);
    const len = Math.hypot(b.x - a.x, b.z - a.z);
    const dx = (b.x - a.x) / len;
    const dz = (b.z - a.z) / len;
    const rx = dz;
    const rz = -dx;
    return {
      start: { x: a.x + dx * LANE_TRIM + rx * LANE_OFFSET, z: a.z + dz * LANE_TRIM + rz * LANE_OFFSET },
      end: { x: b.x - dx * LANE_TRIM + rx * LANE_OFFSET, z: b.z - dz * LANE_TRIM + rz * LANE_OFFSET },
      dx,
      dz,
    };
  }

  private chooseNext(from: number, to: number, ai?: AiState, vehicle?: Vehicle, ctx?: TrafficContext): number {
    const options = this.node(to).neighbors.filter((n) => n !== from);
    if (options.length === 0) return from;
    if (ai?.mode === "flee" && ctx && vehicle) {
      // Prefer roads leading away from the player, with some randomness.
      let best = options[0];
      let bestScore = -Infinity;
      for (const o of options) {
        const n = this.node(o);
        const score = Math.sqrt(dist2(n.x, n.z, ctx.player.x, ctx.player.z)) + this.rng.range(0, 140);
        if (score > bestScore) {
          bestScore = score;
          best = o;
        }
      }
      return best;
    }
    // Slight preference for going straight.
    const a = this.node(from);
    const b = this.node(to);
    const straight = options.find((o) => {
      const c = this.node(o);
      return Math.sign(c.x - b.x) === Math.sign(b.x - a.x) && Math.sign(c.z - b.z) === Math.sign(b.z - a.z);
    });
    if (straight !== undefined && this.rng.chance(ai?.bus ? 0.65 : 0.5)) return straight;
    return this.rng.pick(options);
  }

  /** Builds the polyline for the current lane plus the turn into the next lane. */
  private buildPath(ai: AiState) {
    const cur = this.laneEnds(ai.from, ai.to);
    const nxt = this.laneEnds(ai.to, ai.next);
    const pts: Vec2[] = [cur.start, cur.end];
    // Quadratic bezier through the intersection.
    const straight = Math.abs(cur.dx - nxt.dx) < 0.01 && Math.abs(cur.dz - nxt.dz) < 0.01;
    let ctrl: Vec2;
    if (straight) ctrl = { x: (cur.end.x + nxt.start.x) / 2, z: (cur.end.z + nxt.start.z) / 2 };
    else {
      // Intersection of incoming lane line and outgoing lane line.
      ctrl = Math.abs(cur.dx) > 0.5 ? { x: nxt.start.x, z: cur.end.z } : { x: cur.end.x, z: nxt.start.z };
    }
    const n = straight ? 3 : 10;
    for (let i = 1; i < n; i++) {
      const t = i / n;
      const u = 1 - t;
      pts.push({
        x: u * u * cur.end.x + 2 * u * t * ctrl.x + t * t * nxt.start.x,
        z: u * u * cur.end.z + 2 * u * t * ctrl.z + t * t * nxt.start.z,
      });
    }
    pts.push(nxt.start);
    ai.path = pts;
    ai.pathIndex = 0;
  }

  private newAi(from: number, to: number, mode: DriveMode = "traffic"): AiState {
    const ai: AiState = {
      mode, from, to, next: 0, path: [], pathIndex: 0, cruise: this.rng.range(11, 14),
      yieldTimer: 0, stuck: 0, will: 100, surrendered: false, slowTimer: 0,
      lat: 0, blocked: 0, overtake: 0, wait: 0, dwell: 0, servedStop: null,
    };
    ai.next = this.chooseNext(from, to, ai);
    this.buildPath(ai);
    return ai;
  }

  /** Spawns an AI car on the lane from `from` to `to`, at fraction t of the lane. */
  spawnOnEdge(from: number, to: number, t: number, model?: VehicleModel, color?: string, mode: DriveMode = "traffic"): Vehicle {
    const lane = this.laneEnds(from, to);
    const x = lane.start.x + (lane.end.x - lane.start.x) * t;
    const z = lane.start.z + (lane.end.z - lane.start.z) * t;
    const heading = Math.atan2(lane.dx, lane.dz);
    const m = model ?? this.rng.pick(CIVILIAN_MODELS);
    const v = new Vehicle(this.scene, this.factory, m, x, z, heading, color ?? this.rng.pick(CAR_COLORS));
    v.driver = "ai";
    v.ai = this.newAi(from, to, mode);
    const speed = mode === "flee" ? 15 : 8;
    v.body.vx = lane.dx * speed;
    v.body.vz = lane.dz * speed;
    this.vehicles.push(v);
    return v;
  }

  /** Spawns a city bus (a dedicated model if one exists, otherwise a dressed-up van). */
  private spawnBus(from: number, to: number, t: number): Vehicle {
    const color = this.rng.pick(BUS_COLORS);
    if ("bus" in VEHICLE_SPECS) {
      const v = this.spawnOnEdge(from, to, t, "bus" as VehicleModel, color);
      const ai = v.ai as AiState;
      ai.bus = true;
      ai.cruise = this.rng.range(9, 10.5);
      return v;
    }
    const v = this.spawnOnEdge(from, to, t, "van", color);
    const ai = v.ai as AiState;
    ai.bus = true;
    ai.cruise = this.rng.range(9, 10.5);
    Object.assign(v.body.spec, {
      length: BUS_SPEC.length, width: BUS_SPEC.width, height: BUS_SPEC.height, wheelBase: BUS_SPEC.wheelBase,
      mass: 9000, maxSpeed: 17, accel: 3.6, brake: 9, maxSteer: 0.7,
    });
    const wheels = new Set(v.root.getChildMeshes(true));
    for (const m of v.root.getChildMeshes(false)) if (!wheels.has(m)) m.setEnabled(false);
    for (const w of wheels) {
      const k = BUS_SPEC.wheelRadius / Math.max(0.1, w.position.y);
      w.position.set(Math.sign(w.position.x) * BUS_SPEC.wheelX, BUS_SPEC.wheelRadius, Math.sign(w.position.z) * (BUS_SPEC.wheelBase / 2));
      w.scaling.scaleInPlace(k);
    }
    const shell = busShell(this.scene, color);
    shell.parent = v.root;
    ShadowHooks.add(shell);
    this.shells.set(v, shell);
    return v;
  }

  /** Picks a random lane between minD and maxD from a point (optionally out of view). */
  randomEdgeNear(x: number, z: number, minD: number, maxD: number, avoidView?: { fx: number; fz: number }): [number, number] | null {
    for (let tries = 0; tries < 40; tries++) {
      const n = this.rng.pick(this.city.nodes);
      const to = this.rng.pick(n.neighbors);
      const m = this.node(to);
      const mx = (n.x + m.x) / 2;
      const mz = (n.z + m.z) / 2;
      const d = Math.hypot(mx - x, mz - z);
      if (d < minD || d > maxD) continue;
      if (avoidView && d < 170) {
        const dot = ((mx - x) * avoidView.fx + (mz - z) * avoidView.fz) / d;
        if (dot > 0.2) continue;
      }
      if (this.vehicles.some((v) => dist2(v.x, v.z, mx, mz) < 400)) continue;
      return [n.id, to];
    }
    return null;
  }

  remove(v: Vehicle) {
    const i = this.vehicles.indexOf(v);
    if (i >= 0) this.vehicles.splice(i, 1);
    const shell = this.shells.get(v);
    if (shell) {
      ShadowHooks.remove(shell);
      this.shells.delete(v);
    }
    if (this.parkedSet.delete(v)) {
      for (const [k, p] of this.parked) if (p === v) this.parked.delete(k);
    }
    v.dispose();
  }

  /** Puts a vehicle (e.g. a suspect) under flee AI. */
  makeFlee(v: Vehicle) {
    const ai = v.ai as AiState;
    ai.mode = "flee";
    ai.cruise = 26;
    ai.will = 100;
  }

  /** True for curb-parked ambient cars. */
  isParked(v: Vehicle): boolean {
    return this.parkedSet.has(v);
  }

  update(dt: number, ctx: TrafficContext, allVehicles: Vehicle[]) {
    this.signals.update(dt);
    if (!this.enabled) return;
    const t0 = performance.now();
    this.frame++;
    const px = ctx.player.x;
    const pz = ctx.player.z;

    // Despawn far away civilians.
    for (const v of [...this.vehicles]) {
      if (v.persistent || v.driver === "player" || this.parkedSet.has(v)) continue;
      if (dist2(v.x, v.z, px, pz) > this.despawnRadius ** 2) this.remove(v);
    }
    // Spawn to keep density up.
    let civCount = 0;
    let buses = 0;
    for (const v of this.vehicles) {
      if (v.persistent || this.parkedSet.has(v)) continue;
      civCount++;
      if ((v.ai as AiState | null)?.bus) buses++;
    }
    if (civCount < this.maxCars) {
      const edge = this.randomEdgeNear(px, pz, 70, this.spawnRadius, { fx: ctx.cameraForward.x, fz: ctx.cameraForward.z });
      if (edge) {
        const t = this.rng.range(0.1, 0.9);
        const lane = this.laneEnds(edge[0], edge[1]);
        const sx = lane.start.x + (lane.end.x - lane.start.x) * t;
        const sz = lane.start.z + (lane.end.z - lane.start.z) * t;
        if (!this.vehicles.some((v) => dist2(v.x, v.z, sx, sz) < 14 * 14)) {
          if (buses < this.maxBuses && this.rng.chance(0.12)) this.spawnBus(edge[0], edge[1], t);
          else this.spawnOnEdge(edge[0], edge[1], t);
        }
      }
    }
    this.updateParked(px, pz, ctx.cameraForward);

    // People on the road: pedestrians plus the player on foot.
    this.obstacles.length = 0;
    for (const c of this.crossers) this.obstacles.push(c);
    if (!ctx.player.vehicle) {
      this.playerObstacle.x = px;
      this.playerObstacle.z = pz;
      this.obstacles.push(this.playerObstacle);
    }

    const playerVeh = ctx.player.vehicle;
    for (const v of [...this.vehicles]) {
      if (v.driver !== "ai" || !v.ai || v.disposed) continue;
      this.drive(v, v.ai as AiState, dt, ctx, allVehicles, playerVeh);
    }
    for (const s of this.busStops) if (s.busTimer > 0 && this.frame % 30 === 0 && !this.busNear(s)) s.busTimer = 0;
    this.lastMs = performance.now() - t0;
  }

  private busNear(s: BusStop) {
    for (const v of this.vehicles) if ((v.ai as AiState | null)?.bus && dist2(v.x, v.z, s.x, s.z) < 100) return true;
    return false;
  }

  private visible(x: number, z: number, px: number, pz: number, fwd: Vec2, far = 110) {
    const d = Math.hypot(x - px, z - pz);
    if (d < 35) return true;
    if (d > far) return false;
    return ((x - px) * fwd.x + (z - pz) * fwd.z) / d > 0.15;
  }

  /** Keeps curb-parked cars around the player (deterministic slots, spawned out of sight). */
  private updateParked(px: number, pz: number, fwd: Vec2) {
    for (const [k, v] of this.parked) {
      if (v.disposed) {
        this.parked.delete(k);
        this.parkedSet.delete(v);
        continue;
      }
      const d2 = dist2(v.x, v.z, px, pz);
      const slot = this.parkSlots[k];
      const displaced = dist2(v.x, v.z, slot.x, slot.z) > 9;
      if (d2 > 175 * 175 || (displaced && !this.visible(v.x, v.z, px, pz, fwd))) this.remove(v);
    }
    if (this.frame % 10 !== 0 || this.parked.size >= this.maxParked) return;
    // Fill the nearest free hidden slots.
    const cands: { i: number; d: number }[] = [];
    for (let i = 0; i < this.parkSlots.length; i++) {
      const s = this.parkSlots[i];
      const d2 = dist2(s.x, s.z, px, pz);
      if (d2 > 160 * 160 || this.parked.has(i)) continue;
      cands.push({ i, d: d2 });
    }
    cands.sort((a, b) => a.d - b.d);
    let budget = 3;
    for (const c of cands) {
      if (this.parked.size >= this.maxParked || budget <= 0) break;
      const s = this.parkSlots[c.i];
      if (this.visible(s.x, s.z, px, pz, fwd)) continue;
      if (this.vehicles.some((v) => dist2(v.x, v.z, s.x, s.z) < 7 * 7)) continue;
      budget--;
      const r = new Rng(c.i * 7919 + 13);
      const model = r.pick(CIVILIAN_MODELS);
      const v = new Vehicle(this.scene, this.factory, model, s.x, s.z, s.heading + r.range(-0.03, 0.03), r.pick(CAR_COLORS));
      v.driver = "none";
      v.controls = { throttle: 0, brake: 1, steer: 0, handbrake: true };
      this.vehicles.push(v);
      this.parked.set(c.i, v);
      this.parkedSet.add(v);
    }
  }

  private drive(v: Vehicle, ai: AiState, dt: number, ctx: TrafficContext, all: Vehicle[], playerVeh: Vehicle | null) {
    const b = v.body;
    if (ai.mode === "parked" || ai.surrendered) {
      v.controls = { throttle: 0, brake: 1, steer: 0, handbrake: true };
      return;
    }

    // Advance along the path.
    const lookahead = 5 + Math.abs(b.speed) * 0.45 + (ai.bus ? 2 : 0);
    while (ai.pathIndex < ai.path.length - 1) {
      const p = ai.path[ai.pathIndex + 1];
      const prev = ai.path[ai.pathIndex];
      const segx = p.x - prev.x;
      const segz = p.z - prev.z;
      const t = ((b.x - prev.x) * segx + (b.z - prev.z) * segz) / (segx * segx + segz * segz || 1);
      if (t >= 1 || dist2(b.x, b.z, p.x, p.z) < 4) ai.pathIndex++;
      else break;
    }
    if (ai.pathIndex >= ai.path.length - 1) {
      ai.from = ai.to;
      ai.to = ai.next;
      ai.next = this.chooseNext(ai.from, ai.to, ai, v, ctx);
      this.buildPath(ai);
    }
    // Lookahead target point along the polyline.
    let target = ai.path[Math.min(ai.pathIndex + 1, ai.path.length - 1)];
    let remaining = lookahead;
    let cx = b.x;
    let cz = b.z;
    for (let i = ai.pathIndex + 1; i < ai.path.length; i++) {
      const p = ai.path[i];
      const d = Math.hypot(p.x - cx, p.z - cz);
      if (d >= remaining) {
        target = { x: cx + ((p.x - cx) / d) * remaining, z: cz + ((p.z - cz) / d) * remaining };
        break;
      }
      remaining -= d;
      cx = p.x;
      cz = p.z;
      target = p;
    }

    let desired = ai.cruise;
    const fx = b.forwardX;
    const fz = b.forwardZ;
    const lane = this.laneEnds(ai.from, ai.to);
    const distToEnd = (lane.end.x - b.x) * lane.dx + (lane.end.z - b.z) * lane.dz;
    const nextLane = this.laneEnds(ai.to, ai.next);
    const turning = Math.abs(lane.dx - nextLane.dx) > 0.01 || Math.abs(lane.dz - nextLane.dz) > 0.01;
    let latTarget = 0;

    // Pull over when an emergency vehicle with siren approaches from behind.
    if (ai.mode === "traffic" && playerVeh && playerVeh.sirenOn && v.tag !== "speeder") {
      const dx = playerVeh.x - b.x;
      const dz = playerVeh.z - b.z;
      const d2 = dx * dx + dz * dz;
      if (d2 < 50 * 50 && dx * fx + dz * fz < 4 && Math.abs(angleDiff(playerVeh.heading, b.heading)) < 1.2) ai.yieldTimer = 2.5;
    }
    if (ai.yieldTimer > 0 && ai.mode === "traffic") {
      ai.yieldTimer -= dt;
      const blocked = ai.pathIndex === 0 && this.curbBlocked(b.x, b.z, fx, fz);
      latTarget = blocked || ai.pathIndex > 0 ? 0.8 : 2.4;
      desired = Math.min(desired, blocked ? 0 : 3);
    }

    if (ai.mode === "pullover" && ai.pullTarget) {
      target = ai.pullTarget;
      const d = Math.hypot(target.x - b.x, target.z - b.z);
      const behind = (target.x - b.x) * b.forwardX + (target.z - b.z) * b.forwardZ < 0.5;
      ai.slowTimer += dt;
      desired = Math.min(6, d * 0.5);
      if (d < 4 || behind || ai.slowTimer > 7) {
        v.controls = { throttle: 0, brake: 1, steer: 0, handbrake: true };
        return;
      }
    }

    let atSignal = false;
    if (ai.mode === "traffic") {
      // Traffic signals.
      if (ai.pathIndex === 0) {
        const axis = Math.abs(lane.dx) > 0.5 ? "ew" : "ns";
        const sig = this.signals.state(axis);
        if (sig !== "green" && distToEnd > 1.5 && !(sig === "yellow" && distToEnd < 10)) {
          const cap = Math.sqrt(Math.max(0, distToEnd - 1.5) * 2 * 4);
          if (cap < desired) {
            desired = cap;
            atSignal = distToEnd < 40;
          }
        }
      }
      // Ease off for corners.
      const turnSpeed = ai.bus ? 5 : 6.5;
      if (turning) {
        if (ai.pathIndex === 0 && distToEnd < 30) desired = Math.min(desired, turnSpeed + Math.max(0, distToEnd) * 0.3);
        else if (ai.pathIndex > 0) desired = Math.min(desired, turnSpeed);
      }
      if (ai.bus) {
        const r = this.busStop(v, ai, dt, lane, desired);
        desired = r.desired;
        if (r.lat > latTarget) latTarget = r.lat;
      }
    }

    if (ai.mode === "flee") {
      desired = ai.cruise * (0.45 + 0.55 * b.tireHealth);
      if (ai.slowTimer > 0) {
        ai.slowTimer -= dt;
        desired *= 0.5;
      }
      // Slow down for corners.
      const turnAhead = ai.pathIndex >= 1 && ai.pathIndex < ai.path.length - 2;
      if (turnAhead) desired = Math.min(desired, 12);
      else if (turning && distToEnd < 30) desired = Math.min(desired, 12 + distToEnd * 0.5);
    }

    if (v.tag === "speeder" && ai.mode === "traffic") desired = 21;

    // Car following.
    let nearest = Infinity;
    let blocker: Vehicle | null = null;
    const overtaking = (ai.overtake ?? 0) > 0;
    for (const o of all) {
      if (o === v) continue;
      const dx = o.x - b.x;
      const dz = o.z - b.z;
      const ahead = dx * fx + dz * fz;
      if (ahead <= 0 || ahead > 32) continue;
      const lateral = dx * fz - dz * fx;
      if (Math.abs(lateral) > (b.spec.width + o.body.spec.width) / 2 + 0.1) continue;
      if (overtaking && Math.abs(o.body.speed) < 0.3 && this.isObstacle(o)) continue;
      // Two AI cars nosing into each other at a junction: the lower id goes first.
      if (o.driver === "ai" && v.id < o.id && Math.abs(angleDiff(o.heading, b.heading)) > 0.5) {
        const back = -dx * o.body.forwardX - dz * o.body.forwardZ;
        const backLat = Math.abs(-dx * o.body.forwardZ + dz * o.body.forwardX);
        if (back > 0 && backLat < (b.spec.width + o.body.spec.width) / 2 + 0.3) continue;
      }
      const gap = ahead - (b.spec.length + o.body.spec.length) / 2;
      if (gap < nearest) {
        nearest = gap;
        blocker = o;
      }
    }
    if (nearest < Infinity && ai.mode !== "flee") desired = Math.min(desired, Math.max(0, (nearest - 2.5) * 0.9));
    else if (nearest < 6 && ai.mode === "flee") desired = Math.min(desired, 8);

    // Overtake stationary obstacles (abandoned cars, stopped mission cars) instead of queueing forever.
    if (ai.mode === "traffic") {
      const stationary = blocker && nearest < 12 && Math.abs(blocker.body.speed) < 0.3 && this.isObstacle(blocker);
      if (stationary && !atSignal && ai.pathIndex === 0) ai.blocked = (ai.blocked ?? 0) + dt;
      else ai.blocked = Math.max(0, (ai.blocked ?? 0) - dt * 2);
      if ((ai.blocked ?? 0) > 2.5 && ai.pathIndex === 0 && distToEnd > 22 && this.oncomingClear(v, all)) {
        ai.overtake = 4.5;
        ai.blocked = 0;
      }
      if ((ai.overtake ?? 0) > 0) {
        ai.overtake = (ai.overtake ?? 0) - dt;
        if (ai.pathIndex > 0 || distToEnd < 8) ai.overtake = 0;
        latTarget = -2 * LANE_OFFSET;
        desired = Math.min(desired, 7);
      }
    }

    // Stop for people on the road.
    if (this.obstacles.length && ai.mode !== "pullover") {
      const d = obstacleAlongPath(ai.path, ai.pathIndex, b.x, b.z, 28, this.obstacles, b.spec.width / 2 + 1.1);
      if (d < Infinity) desired = Math.min(desired, stoppingSpeed(d, b.spec.length / 2 + 2.2, 5));
    }

    // Smooth sideways offset.
    ai.lat = (ai.lat ?? 0) + (latTarget - (ai.lat ?? 0)) * Math.min(1, dt * (overtaking ? 2.5 : 1.6));
    if (Math.abs(ai.lat) > 0.01 && ai.mode !== "pullover") {
      target = { x: target.x + fz * ai.lat, z: target.z - fx * ai.lat };
    }

    // Pure pursuit steering.
    const dx = target.x - b.x;
    const dz = target.z - b.z;
    const lz = dx * fx + dz * fz;
    const lx = dx * fz - dz * fx;
    const alpha = Math.atan2(lx, Math.max(lz, 0.1));
    const steer = clamp(alpha * 2.2, -1, 1);
    const err = desired - b.speed;
    v.controls = {
      throttle: clamp(err * 0.4, 0, 1),
      brake: clamp(-err * 0.35, 0, 1) + (desired < 0.3 && b.speed < 1 ? 0.6 : 0),
      steer,
      handbrake: false,
    };

    // Unstick: if blocked for a while, reverse a little.
    if (Math.abs(b.speed) < 0.4 && desired > 3) ai.stuck += dt;
    else ai.stuck = Math.max(0, ai.stuck - dt);
    if (ai.stuck > 3) {
      v.controls = { throttle: 0, brake: 1, steer: -steer, handbrake: false };
      if (ai.stuck > 4.5) ai.stuck = 0;
    }

    // Hopeless jam out of sight: quietly tow the car away.
    if (Math.abs(b.speed) < 0.5 && !atSignal) ai.wait = (ai.wait ?? 0) + dt;
    else if (Math.abs(b.speed) > 2) ai.wait = 0;
    if ((ai.wait ?? 0) > 40 && ai.mode === "traffic" && !v.persistent && !v.tag) {
      if (!this.visible(v.x, v.z, ctx.player.x, ctx.player.z, ctx.cameraForward, 140)) this.remove(v);
    }
  }

  /** Vehicles that will not move on their own soon (parked, abandoned, pulled over, stopped suspects). */
  private isObstacle(o: Vehicle): boolean {
    if (o.driver !== "ai") return true;
    const a = o.ai as AiState | null;
    return !a || a.mode === "parked" || a.mode === "pullover" || a.surrendered;
  }

  /** True when the opposite lane ahead is free for overtaking. */
  private oncomingClear(v: Vehicle, all: Vehicle[]): boolean {
    const b = v.body;
    const fx = b.forwardX;
    const fz = b.forwardZ;
    for (const o of all) {
      if (o === v) continue;
      const dx = o.x - b.x;
      const dz = o.z - b.z;
      const ahead = dx * fx + dz * fz;
      const lateral = dx * fz - dz * fx;
      if (ahead > -8 && ahead < 45 && lateral < -2 * LANE_OFFSET + 3.2 && lateral > -2 * LANE_OFFSET - 3.2) {
        if (Math.abs(o.body.speed) > 0.3 || ahead < 20) return false;
      }
    }
    return true;
  }

  /** True when a parked car sits at the curb right beside/ahead of a car. */
  private curbBlocked(x: number, z: number, fx: number, fz: number): boolean {
    for (const o of this.parkedSet) {
      const dx = o.x - x;
      const dz = o.z - z;
      const ahead = dx * fx + dz * fz;
      if (ahead < -6 || ahead > 18) continue;
      const lateral = dx * fz - dz * fx;
      if (lateral > 1 && lateral < 4) return true;
    }
    return false;
  }

  /** Bus stop behaviour: glide to the curb, open doors for a few seconds, merge back. */
  private busStop(v: Vehicle, ai: AiState, dt: number, lane: { start: Vec2; dx: number; dz: number }, desired: number) {
    const stop = this.stopByLane.get(ai.from * 10000 + ai.to);
    if (!stop || ai.servedStop === stop || ai.pathIndex > 0) return { desired, lat: 0 };
    const b = v.body;
    const along = (stop.x - b.x) * lane.dx + (stop.z - b.z) * lane.dz;
    if (along < -2) {
      ai.servedStop = stop;
      return { desired, lat: 0 };
    }
    if (along > 50) return { desired, lat: 0 };
    const lat = (BUS_STOP_LANE - LANE_OFFSET) * clamp(1 - (along - 3) / 24, 0, 1);
    desired = Math.min(desired, Math.max(stoppingSpeed(along, 0.2, 1.4), along > 1 ? 1.2 : 0));
    if (along < 1.5 && Math.abs(b.speed) < 0.6) {
      ai.dwell = (ai.dwell ?? 0) + dt;
      stop.busTimer = Math.max(0.01, 6 - ai.dwell);
      desired = 0;
      if (ai.dwell > 6) {
        ai.servedStop = stop;
        ai.dwell = 0;
        stop.busTimer = 0;
      }
    }
    return { desired, lat };
  }

  /** Asks an AI car to pull over to the curb on its right. */
  pullOver(v: Vehicle) {
    const ai = v.ai as AiState;
    if (!ai) return;
    const fx = v.body.forwardX;
    const fz = v.body.forwardZ;
    ai.mode = "pullover";
    ai.slowTimer = 0;
    // Stop next to (not into) curb-parked cars.
    const tx = v.x + fx * 16;
    const tz = v.z + fz * 16;
    const side = this.curbBlocked(tx - fx * 8, tz - fz * 8, fx, fz) ? 1.2 : 2.8;
    ai.pullTarget = { x: tx + fz * side, z: tz - fx * side };
  }
}
