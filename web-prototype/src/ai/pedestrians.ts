import type { Scene } from "@babylonjs/core";
import { Character, randomLook, type CharacterFactory, type Pose } from "../entities/character";
import type { Vehicle } from "../entities/vehicle";
import type { CollisionWorld } from "../physics/collision";
import { SIDEWALK, isOnRoad, type Block, type City } from "../world/cityGen";
import { dampAngle, dist2, type Vec2 } from "../core/math";
import { Rng } from "../core/rng";
import {
  blockCrossings, blockPedWeight, loopLength, loopParam, loopPos, passedParam, pedWalkTime, weightedIndex,
  type BusStop, type Crossing, type LoopPos,
} from "./ambientLogic";
import { Dog, DogFactory } from "./ambientMeshes";

// Poses used by ambient people (falls back to the basic set the character supports).
const POSE_SIT: Pose = "sit";
const POSE_TALK: Pose = "wave";
const POSE_WAVE: Pose = "wave";

type Kind = "walker" | "jogger" | "dogWalker" | "chatter" | "sitter" | "kid" | "waiter";
type State = "loop" | "route" | "stand" | "sit" | "play";

interface Seat {
  x: number;
  z: number;
  heading: number;
  block: number;
  taken: Ped | null;
}

interface Ped {
  id: number;
  ch: Character;
  kind: Kind;
  state: State;
  block: Block;
  /** Sidewalk loop walking. */
  t: number;
  dir: number;
  speed: number;
  inset: number;
  back: number;
  crossS: number[];
  crossings: Crossing[];
  cooldown: number;
  /** Base position (before the dodge offset). */
  x: number;
  z: number;
  route: Vec2[];
  routeIdx: number;
  crossing: Crossing | null;
  waiting: number;
  offX: number;
  offZ: number;
  diveTimer: number;
  idle: number;
  waveTimer: number;
  lookTimer: number;
  lookX: number;
  lookZ: number;
  timer: number;
  face: number;
  waved: boolean;
  sirenSeen: boolean;
  remove: boolean;
  dog: Dog | null;
  seat: Seat | null;
  stop: BusStop | null;
  leader: Ped | null;
  tx: number;
  tz: number;
  /** Accumulated time for low-frequency (far away) updates. */
  acc: number;
}

const PED_R = 0.35;
const DOG_R = 0.3;
const NEAR_LOD = 85;
const DESPAWN = 230;
const tmpLoop: LoopPos = { x: 0, z: 0, hx: 0, hz: 0 };

/**
 * Ambient city life on foot: walkers, joggers, dog walkers, chatting groups, people on benches,
 * kids playing tag in parks and people waiting for the bus. Pedestrians use zebra crossings when the
 * signal allows and always get out of the way of vehicles (a vehicle can never overlap a pedestrian).
 */
export class PedestrianSystem {
  readonly peds: Ped[] = [];
  private rng = new Rng(777);
  maxPeds = 36;
  /** Called when a pedestrian had to dive out of the way of the player's car. */
  onNearMiss: ((x: number, z: number) => void) | null = null;
  /** Traffic signal clock (enables zebra crossings). */
  signals: { t: number } | null = null;
  /** Bus stops shared with the traffic system. */
  busStops: BusStop[] = [];
  /** Camera forward, used to spawn people out of sight. */
  view: Vec2 | null = null;
  /** Positions of people currently on the road (drivers stop for them). Refilled every frame. */
  readonly crossers: Vec2[] = [];
  /** CPU time of the last update in ms. */
  lastMs = 0;

  private seats: Seat[] = [];
  private crossCache = new Map<number, Crossing[]>();
  private dogFactory: DogFactory | null = null;
  private nextId = 1;
  private frame = 0;
  private crosserPool: Vec2[] = [];
  private parkBlocks: Block[];
  private servedStops = new Set<BusStop>();
  private weights: number[] = [];

  constructor(
    private scene: Scene,
    private factory: CharacterFactory,
    private city: City,
    private world: CollisionWorld,
  ) {
    for (const p of city.props) {
      if (p.kind !== "bench") continue;
      const fx = Math.sin(p.rot);
      const fz = Math.cos(p.rot);
      const rx = Math.cos(p.rot);
      const rz = -Math.sin(p.rot);
      const blk = city.blocks.find((b) => p.x >= b.x0 && p.x <= b.x1 && p.z >= b.z0 && p.z <= b.z1);
      for (const s of [-0.45, 0.45]) {
        this.seats.push({ x: p.x + rx * s + fx * 0.02, z: p.z + rz * s + fz * 0.02, heading: p.rot + Math.PI, block: blk?.index ?? 0, taken: null });
      }
    }
    this.parkBlocks = city.blocks.filter((b) => b.district === "park");
  }

  // ---------------------------------------------------------------- spawning

  private crossingsOf(b: Block): Crossing[] {
    let c = this.crossCache.get(b.index);
    if (!c) this.crossCache.set(b.index, (c = blockCrossings(this.city, b)));
    return c;
  }

  private setBlock(p: Ped, b: Block) {
    p.block = b;
    p.crossings = this.crossingsOf(b);
    p.crossS = p.crossings.map((c) => loopParam(b, p.inset, c.ax, c.az));
  }

  /** True if a point is a fine place to make someone appear (far away or out of view). */
  private hidden(x: number, z: number, px: number, pz: number, warm: boolean): boolean {
    const d = Math.hypot(x - px, z - pz);
    if (d < (warm ? 30 : 45) || d > 195) return false;
    if (d > 115 || !this.view) return true;
    return ((x - px) * this.view.x + (z - pz) * this.view.z) / d < 0.2;
  }

  private newPed(kind: Kind, b: Block, child = false): Ped {
    const ch = new Character(this.scene, this.factory, randomLook(this.rng, child));
    const p: Ped = {
      id: this.nextId++, ch, kind, state: "loop", block: b, t: 0, dir: this.rng.chance(0.5) ? 1 : -1,
      speed: this.rng.range(1.1, 1.6), inset: this.rng.range(1.0, 2.2), back: 0, crossS: [], crossings: [], cooldown: 0,
      x: 0, z: 0, route: [], routeIdx: 0, crossing: null, waiting: 0, offX: 0, offZ: 0, diveTimer: 0, idle: 0,
      waveTimer: 0, lookTimer: 0, lookX: 0, lookZ: 0, timer: 0, face: 0, waved: false, sirenSeen: false, remove: false,
      dog: null, seat: null, stop: null, leader: null, tx: 0, tz: 0, acc: 0,
    };
    ch.y = 0.16;
    this.peds.push(p);
    return p;
  }

  private setPos(p: Ped, x: number, z: number) {
    p.x = x;
    p.z = z;
    p.ch.x = x;
    p.ch.z = z;
  }

  private pickBlock(px: number, pz: number): Block | undefined {
    const blocks = this.city.blocks;
    const w = this.weights;
    for (let i = 0; i < blocks.length; i++) {
      const b = blocks[i];
      const d = Math.hypot(b.cx - px, b.cz - pz);
      w[i] = d > 20 && d < 200 ? blockPedWeight(b) : 0;
    }
    const i = weightedIndex(w, this.rng.next());
    return i < 0 ? undefined : blocks[i];
  }

  private spawnWalker(px: number, pz: number, warm: boolean): boolean {
    const b = this.pickBlock(px, pz);
    if (!b) return false;
    const r = this.rng.next();
    const kind: Kind = r < 0.16 ? "jogger" : r < 0.3 ? "dogWalker" : "walker";
    for (let k = 0; k < 6; k++) {
      const inset = this.rng.range(1.0, 2.2);
      const t = this.rng.range(0, loopLength(b, inset));
      const pos = loopPos(b, inset, t, tmpLoop);
      if (!this.hidden(pos.x, pos.z, px, pz, warm)) continue;
      const p = this.newPed(kind, b, kind === "walker" && this.rng.chance(0.12));
      p.inset = inset;
      this.setBlock(p, b);
      if (kind === "jogger") p.speed = this.rng.range(2.7, 3.4);
      p.t = t;
      this.setPos(p, pos.x, pos.z);
      p.ch.heading = Math.atan2(pos.hx * p.dir, pos.hz * p.dir);
      if (kind === "dogWalker") {
        p.speed = this.rng.range(0.95, 1.25);
        this.dogFactory ??= new DogFactory(this.scene);
        p.dog = new Dog(this.scene, this.dogFactory, this.rng.int(0, 5), this.rng.range(0.75, 1.25));
        p.dog.x = p.x;
        p.dog.z = p.z;
      }
      return true;
    }
    return false;
  }

  private spawnChat(px: number, pz: number, warm: boolean): boolean {
    const b = this.pickBlock(px, pz);
    if (!b) return false;
    const inset = this.rng.range(1.6, 2.2);
    const t = this.rng.range(0, loopLength(b, inset));
    const pos = loopPos(b, inset, t, tmpLoop);
    if (!this.hidden(pos.x, pos.z, px, pz, warm)) return false;
    // Shift the group slightly inward, away from the curb.
    const cx = pos.x - pos.hz * 0.3;
    const cz = pos.z + pos.hx * 0.3;
    const n = this.rng.chance(0.4) ? 3 : 2;
    const a0 = this.rng.range(0, Math.PI * 2);
    const timer = this.rng.range(25, 70);
    for (let i = 0; i < n; i++) {
      const p = this.newPed("chatter", b, this.rng.chance(0.1));
      p.inset = inset;
      this.setBlock(p, b);
      p.state = "stand";
      const a = a0 + (i / n) * Math.PI * 2;
      this.setPos(p, cx + Math.sin(a) * 0.62, cz + Math.cos(a) * 0.62);
      p.face = Math.atan2(cx - p.x, cz - p.z);
      p.ch.heading = p.face;
      p.timer = timer + i;
    }
    return true;
  }

  private spawnSitter(px: number, pz: number, warm: boolean): boolean {
    const free = this.seats.filter((s) => !s.taken && this.hidden(s.x, s.z, px, pz, warm));
    if (!free.length) return false;
    const s = this.rng.pick(free);
    const p = this.newPed("sitter", this.city.blocks[s.block], this.rng.chance(0.12));
    p.state = "sit";
    p.seat = s;
    s.taken = p;
    this.setPos(p, s.x, s.z);
    p.face = s.heading;
    p.ch.heading = s.heading;
    p.ch.pose = POSE_SIT;
    return true;
  }

  private parkPoint(b: Block): Vec2 {
    const m = SIDEWALK + 4;
    for (let k = 0; k < 10; k++) {
      const x = this.rng.range(b.x0 + m, b.x1 - m);
      const z = this.rng.range(b.z0 + m, b.z1 - m);
      if (b.pond && Math.hypot(x - b.pond.x, z - b.pond.z) < b.pond.r + 2) continue;
      return { x, z };
    }
    return { x: b.x0 + m + 2, z: b.z0 + m + 2 };
  }

  private spawnKids(px: number, pz: number, warm: boolean): boolean {
    const near = this.parkBlocks.filter((b) => {
      const d = Math.hypot(b.cx - px, b.cz - pz);
      return d < 190 && (warm || d > 70 || !this.view || ((b.cx - px) * this.view.x + (b.cz - pz) * this.view.z) / d < 0.2);
    });
    if (!near.length) return false;
    const b = this.rng.pick(near);
    const at = this.parkPoint(b);
    const n = this.rng.int(2, 4);
    let leader: Ped | null = null;
    for (let i = 0; i < n; i++) {
      const p = this.newPed("kid", b, true);
      p.state = "play";
      this.setPos(p, at.x + this.rng.range(-2, 2), at.z + this.rng.range(-2, 2));
      p.speed = this.rng.range(2.3, 3.0);
      p.leader = leader;
      leader ??= p;
      const t = this.parkPoint(b);
      p.tx = t.x;
      p.tz = t.z;
    }
    return true;
  }

  private spawnWaiter(px: number, pz: number, warm: boolean): boolean {
    const stops = this.busStops.filter((s) => s.busTimer <= 0 && this.hidden(s.wx, s.wz, px, pz, warm));
    if (!stops.length) return false;
    const s = this.rng.pick(stops);
    let here = 0;
    for (const o of this.peds) if (o.stop === s) here++;
    if (here >= 3) return false;
    const p = this.newPed("waiter", this.city.blocks[s.block], this.rng.chance(0.15));
    p.state = "stand";
    p.stop = s;
    const along = this.rng.range(-1.6, 1.6);
    this.setPos(p, s.wx + along * Math.sin(s.heading), s.wz + along * Math.cos(s.heading));
    p.face = Math.atan2(s.x - s.wx, s.z - s.wz) + this.rng.range(-0.8, 0.8);
    p.ch.heading = p.face;
    p.timer = Infinity;
    return true;
  }

  private spawn(px: number, pz: number) {
    const max = this.maxPeds;
    const warm = this.peds.length < max * 0.4;
    let sitters = 0;
    let kids = 0;
    let waiters = 0;
    let chatters = 0;
    for (const p of this.peds) {
      if (p.kind === "sitter") sitters++;
      else if (p.kind === "kid") kids++;
      else if (p.kind === "waiter") waiters++;
      else if (p.kind === "chatter") chatters++;
    }
    const r = this.rng.next();
    if (r < 0.16) {
      if (sitters < max * 0.12 && this.spawnSitter(px, pz, warm)) return;
    } else if (r < 0.3) {
      if (kids < max * 0.14 && this.spawnKids(px, pz, warm)) return;
    } else if (r < 0.4) {
      if (waiters < max * 0.08 && this.spawnWaiter(px, pz, warm)) return;
    } else if (r < 0.52) {
      if (chatters < max * 0.14 && this.spawnChat(px, pz, warm)) return;
    }
    this.spawnWalker(px, pz, warm);
  }

  /** People stepping out of a bus at a stop. */
  private spawnRiders(s: BusStop) {
    const n = this.rng.int(0, 2);
    const b = this.city.blocks[s.block];
    for (let i = 0; i < n && this.peds.length < this.maxPeds + 4; i++) {
      const p = this.newPed("walker", b, this.rng.chance(0.15));
      p.inset = this.rng.range(1.2, 2.0);
      this.setBlock(p, b);
      const door = this.doorPoint(s);
      this.setPos(p, door.x, door.z);
      const t = loopParam(b, p.inset, door.x, door.z) + this.rng.range(-3, 3);
      const target = loopPos(b, p.inset, t);
      p.t = t;
      p.state = "route";
      p.route = [{ x: target.x, z: target.z }];
      p.routeIdx = 0;
      p.cooldown = 4;
    }
  }

  /** Sidewalk point next to the bus door at a stop. */
  private doorPoint(s: BusStop): Vec2 {
    const dx = Math.sin(s.heading);
    const dz = Math.cos(s.heading);
    let nx = s.wx - s.x;
    let nz = s.wz - s.z;
    const along = nx * dx + nz * dz;
    nx -= dx * along;
    nz -= dz * along;
    const l = Math.hypot(nx, nz) || 1;
    return { x: s.x + dx * 3.1 + (nx / l) * 2.05, z: s.z + dz * 3.1 + (nz / l) * 2.05 };
  }

  // ---------------------------------------------------------------- reactions

  /** Everyone nearby cheers (waves) towards a point, e.g. after a mission success. */
  cheer(x: number, z: number, radius = 45) {
    for (const p of this.peds) {
      if (p.state === "sit" || p.diveTimer > 0) continue;
      if (dist2(p.ch.x, p.ch.z, x, z) > radius * radius) continue;
      if (p.state === "route" && p.crossing && p.routeIdx === 1 && p.waiting <= 0) continue;
      p.waveTimer = this.rng.range(2.5, 4);
      p.lookX = x;
      p.lookZ = z;
      p.ch.restartPose(POSE_WAVE);
    }
  }

  private dispose(p: Ped) {
    p.ch.dispose();
    p.dog?.dispose();
    if (p.seat) p.seat.taken = null;
  }

  // ---------------------------------------------------------------- update

  update(dt: number, px: number, pz: number, vehicles: Vehicle[], playerVehicle: Vehicle | null) {
    const t0 = performance.now();
    this.frame++;
    let removed = false;
    for (let i = this.peds.length - 1; i >= 0; i--) {
      const p = this.peds[i];
      if (p.remove || dist2(p.ch.x, p.ch.z, px, pz) > DESPAWN * DESPAWN) {
        p.remove = true;
        this.dispose(p);
        this.peds.splice(i, 1);
        removed = true;
      }
    }
    if (removed) for (const p of this.peds) if (p.leader?.remove) p.leader = null;
    for (let k = 0; k < 3 && this.peds.length < this.maxPeds; k++) this.spawn(px, pz);

    // Bus arrivals: a few people get off.
    for (const s of this.busStops) {
      if (s.busTimer > 0) {
        if (!this.servedStops.has(s)) {
          this.servedStops.add(s);
          if (dist2(s.x, s.z, px, pz) < 150 * 150) this.spawnRiders(s);
        }
      } else this.servedStops.delete(s);
    }

    const siren = playerVehicle?.sirenOn ? playerVehicle : null;
    const hero = playerVehicle?.isService ? playerVehicle : null;
    for (const c of this.crossers) this.crosserPool.push(c);
    this.crossers.length = 0;

    for (const p of this.peds) {
      const ch = p.ch;
      const d2 = dist2(ch.x, ch.z, px, pz);
      p.acc += dt;
      const near = d2 < NEAR_LOD * NEAR_LOD;
      const step = near || (this.frame + p.id) % 3 === 0;
      let syncDt = 0;
      if (step) {
        const sdt = Math.min(p.acc, 0.25);
        syncDt = p.acc;
        p.acc = 0;
        if (near) this.react(p, d2, px, pz, siren, hero, playerVehicle);
        this.behave(p, sdt, near && !!siren && d2 < 40 * 40);
        const k = Math.exp(-sdt * 0.6);
        p.offX *= k;
        p.offZ *= k;
        const fixed = { x: p.x + p.offX, z: p.z + p.offZ };
        if (p.state !== "sit") {
          this.world.resolveCircle(fixed, 0.3, 0.5);
          p.offX = fixed.x - p.x;
          p.offZ = fixed.z - p.z;
        }
        ch.x = fixed.x;
        ch.z = fixed.z;
      }
      const pushed = this.keepClear(p, vehicles, playerVehicle, near);
      const onRoad = isOnRoad(ch.x, ch.z);
      ch.y = p.state === "sit" ? 0.68 - 0.42 * (ch.look.scale ?? 1) : onRoad ? 0.02 : 0.16;
      if (onRoad || (p.state === "route" && p.crossing && p.routeIdx === 1 && p.waiting <= 0)) {
        const c = this.crosserPool.pop() ?? { x: 0, z: 0 };
        c.x = ch.x;
        c.z = ch.z;
        this.crossers.push(c);
      }
      if (p.dog) this.updateDog(p, step ? syncDt : 0, vehicles, near);
      if (step || pushed) ch.sync(syncDt);
    }
    this.lastMs = performance.now() - t0;
  }

  /** Waving at heroes, looking at sirens. */
  private react(p: Ped, d2: number, px: number, pz: number, siren: Vehicle | null, hero: Vehicle | null, playerVehicle: Vehicle | null) {
    if (d2 > 45 * 45) {
      p.waved = false;
      p.sirenSeen = false;
      return;
    }
    if (p.diveTimer > 0 || p.waveTimer > 0) return;
    if (siren && !p.sirenSeen && d2 < 35 * 35) {
      p.sirenSeen = true;
      if (p.state === "loop" || p.state === "stand" || p.state === "play") {
        p.lookTimer = this.rng.range(1.2, 2.4);
        p.lookX = px;
        p.lookZ = pz;
      }
    }
    const busy = p.state === "sit" || (p.state === "route" && p.crossing && p.routeIdx === 1 && p.waiting <= 0);
    if (!p.waved && !busy) {
      const range = hero ? 16 : playerVehicle ? 0 : 5;
      if (range > 0 && d2 < range * range) {
        p.waved = true;
        const chance = p.kind === "kid" ? 0.75 : hero ? 0.32 : 0.2;
        if (this.rng.chance(chance)) {
          p.waveTimer = this.rng.range(1.6, 2.6);
          p.lookX = px;
          p.lookZ = pz;
          p.ch.restartPose(POSE_WAVE);
        }
      }
    }
  }

  private basePose(p: Ped): Pose {
    return p.state === "sit" ? POSE_SIT : "auto";
  }

  private behave(p: Ped, dt: number, sirenNear: boolean) {
    const ch = p.ch;
    p.cooldown -= dt;
    // Step back from the curb while a siren is near.
    p.back += ((sirenNear && p.state === "loop" ? 0.8 : 0) - p.back) * Math.min(1, dt * 2);
    if (p.diveTimer > 0) {
      p.diveTimer -= dt;
      if (p.diveTimer <= 0) ch.pose = this.basePose(p);
      ch.speed = 0;
      return;
    }
    if (p.waveTimer > 0) {
      p.waveTimer -= dt;
      ch.speed = 0;
      ch.heading = dampAngle(ch.heading, Math.atan2(p.lookX - ch.x, p.lookZ - ch.z), 6, dt);
      if (p.waveTimer <= 0) ch.pose = this.basePose(p);
      this.followLoop(p, dt, 0);
      return;
    }
    if (p.lookTimer > 0) {
      p.lookTimer -= dt;
      ch.speed = 0;
      ch.heading = dampAngle(ch.heading, Math.atan2(p.lookX - ch.x, p.lookZ - ch.z), 5, dt);
      this.followLoop(p, dt, 0);
      return;
    }
    switch (p.state) {
      case "loop":
        this.walkLoop(p, dt);
        break;
      case "route":
        this.walkRoute(p, dt, sirenNear);
        break;
      case "stand":
        this.stand(p, dt);
        break;
      case "sit":
        ch.speed = 0;
        ch.heading = p.face;
        if (ch.pose !== POSE_SIT) ch.pose = POSE_SIT;
        break;
      case "play":
        this.play(p, dt);
        break;
    }
  }

  private followLoop(p: Ped, dt: number, speed: number) {
    if (p.state !== "loop") return;
    const pos = loopPos(p.block, p.inset + p.back, p.t, tmpLoop);
    p.x = pos.x;
    p.z = pos.z;
    p.ch.speed = speed;
    if (speed > 0) p.ch.heading = dampAngle(p.ch.heading, Math.atan2(pos.hx * p.dir, pos.hz * p.dir), 8, dt);
  }

  private walkLoop(p: Ped, dt: number) {
    if (p.idle > 0) {
      p.idle -= dt;
      this.followLoop(p, dt, 0);
      return;
    }
    const t0 = p.t;
    p.t += p.dir * p.speed * dt;
    if (p.kind !== "jogger" && this.rng.chance(dt * (p.kind === "dogWalker" ? 0.06 : 0.02))) p.idle = this.rng.range(2, 6);
    if (this.rng.chance(dt * 0.006)) p.dir *= -1;
    // Zebra crossings: sometimes cross over to the next block.
    if (this.signals && p.cooldown <= 0) {
      const per = loopLength(p.block, p.inset);
      for (let i = 0; i < p.crossS.length; i++) {
        if (!passedParam(t0, p.t, p.crossS[i], per)) continue;
        p.cooldown = 4;
        if (this.rng.chance(p.kind === "jogger" ? 0.45 : 0.35)) {
          this.startCrossing(p, p.crossings[i]);
          return;
        }
        break;
      }
    }
    this.followLoop(p, dt, p.speed);
  }

  private startCrossing(p: Ped, c: Crossing) {
    const to = this.city.blocks[c.to];
    const s = loopParam(to, p.inset, c.bx, c.bz);
    const end = loopPos(to, p.inset, s);
    p.state = "route";
    p.crossing = c;
    p.route = [{ x: c.ax, z: c.az }, { x: c.bx, z: c.bz }, { x: end.x, z: end.z }];
    p.routeIdx = 0;
    p.waiting = 1;
    p.timer = 0;
  }

  private walkRoute(p: Ped, dt: number, sirenNear: boolean) {
    const ch = p.ch;
    const c = p.crossing;
    if (c && p.routeIdx === 1 && p.waiting > 0) {
      // Waiting at the curb for the walk signal.
      p.timer += dt;
      ch.speed = 0;
      ch.heading = dampAngle(ch.heading, Math.atan2(c.bx - c.ax, c.bz - c.az), 6, dt);
      const walk = this.signals ? pedWalkTime(this.signals.t, c.axis) : 0;
      if (walk > 8.5 && !sirenNear) p.waiting = 0;
      else if (p.timer > 45) {
        // Give up and keep walking on this block.
        p.state = "loop";
        p.crossing = null;
        p.cooldown = 8;
        p.t = loopParam(p.block, p.inset, p.x, p.z);
      }
      return;
    }
    const target = p.route[p.routeIdx];
    const crossingNow = !!c && p.routeIdx === 1;
    const speed = p.kind === "jogger" ? p.speed : crossingNow ? Math.max(p.speed, 1.7) * (sirenNear ? 1.4 : 1) : p.speed;
    const dx = target.x - p.x;
    const dz = target.z - p.z;
    const d = Math.hypot(dx, dz);
    const stepLen = speed * dt;
    if (d <= stepLen + 0.02) {
      p.x = target.x;
      p.z = target.z;
      p.routeIdx++;
      if (p.routeIdx >= p.route.length) {
        if (p.stop) {
          // Boarded the bus.
          p.remove = true;
          return;
        }
        if (c) this.setBlock(p, this.city.blocks[c.to]);
        p.state = "loop";
        p.crossing = null;
        p.t = loopParam(p.block, p.inset, p.x, p.z);
        p.cooldown = 3;
      }
    } else {
      p.x += (dx / d) * stepLen;
      p.z += (dz / d) * stepLen;
      ch.heading = dampAngle(ch.heading, Math.atan2(dx, dz), 8, dt);
    }
    ch.speed = speed;
  }

  private stand(p: Ped, dt: number) {
    const ch = p.ch;
    ch.speed = 0;
    ch.heading = dampAngle(ch.heading, p.face, 4, dt);
    if (p.kind === "waiter" && p.stop) {
      if (p.stop.busTimer > 0.6) {
        p.state = "route";
        p.route = [this.doorPoint(p.stop)];
        p.routeIdx = 0;
        p.speed = 1.5;
      }
      return;
    }
    // Chatting: an occasional hand gesture.
    if (p.idle > 0) {
      p.idle -= dt;
      if (p.idle <= 0) ch.pose = "auto";
    } else if (this.rng.chance(dt * 0.15)) {
      ch.restartPose(POSE_TALK);
      p.idle = this.rng.range(0.6, 1.4);
    }
    p.timer -= dt;
    if (p.timer <= 0) {
      // Say goodbye and walk on.
      ch.pose = "auto";
      p.kind = "walker";
      p.state = "loop";
      p.idle = 0;
      p.t = loopParam(p.block, p.inset, p.x, p.z);
      p.dir = this.rng.chance(0.5) ? 1 : -1;
      p.cooldown = 2;
      // Glide back onto the loop through the dodge offset.
      const pos = loopPos(p.block, p.inset, p.t, tmpLoop);
      p.offX += p.x - pos.x;
      p.offZ += p.z - pos.z;
      p.x = pos.x;
      p.z = pos.z;
    }
  }

  private play(p: Ped, dt: number) {
    const ch = p.ch;
    const b = p.block;
    let tx = p.tx;
    let tz = p.tz;
    let speed = p.speed;
    if (p.leader) {
      // Playing tag: chase the leader.
      tx = p.leader.x;
      tz = p.leader.z;
      if (p.idle <= 0 && dist2(tx, tz, p.x, p.z) < 1.2 * 1.2) {
        // Tagged! The leader runs off somewhere new while the chaser catches their breath.
        const t = this.parkPoint(b);
        p.leader.tx = t.x;
        p.leader.tz = t.z;
        p.leader.idle = 0;
        p.idle = this.rng.range(0.8, 1.6);
      }
    }
    if (p.idle > 0) {
      p.idle -= dt;
      ch.speed = 0;
      if (p.leader) ch.heading = dampAngle(ch.heading, Math.atan2(tx - p.x, tz - p.z), 6, dt);
      return;
    }
    const dx = tx - p.x;
    const dz = tz - p.z;
    const d = Math.hypot(dx, dz);
    if (!p.leader && d < 0.6) {
      const t = this.parkPoint(b);
      p.tx = t.x;
      p.tz = t.z;
      if (this.rng.chance(0.3)) p.idle = this.rng.range(0.8, 2.5);
      ch.speed = 0;
      return;
    }
    if (p.leader) speed *= d > 6 ? 1.1 : 0.9;
    const s = Math.min(speed * dt, d);
    if (d > 0.01) {
      p.x += (dx / d) * s;
      p.z += (dz / d) * s;
      ch.heading = dampAngle(ch.heading, Math.atan2(dx, dz), 8, dt);
    }
    // Stay on the lawn and out of the pond.
    const m = SIDEWALK + 3;
    p.x = Math.max(b.x0 + m, Math.min(b.x1 - m, p.x));
    p.z = Math.max(b.z0 + m, Math.min(b.z1 - m, p.z));
    if (b.pond) {
      const ex = p.x - b.pond.x;
      const ez = p.z - b.pond.z;
      const e = Math.hypot(ex, ez) || 1;
      const r = b.pond.r + 1;
      if (e < r) {
        p.x = b.pond.x + (ex / e) * r;
        p.z = b.pond.z + (ez / e) * r;
      }
    }
    ch.speed = speed;
  }

  // ---------------------------------------------------------------- dogs

  private updateDog(p: Ped, dt: number, vehicles: Vehicle[], near: boolean) {
    const dog = p.dog!;
    const ch = p.ch;
    const s = ch.look.scale ?? 1;
    if (dt > 0) {
      const h = ch.heading;
      const fx = Math.sin(h);
      const fz = Math.cos(h);
      const moving = ch.speed > 0.2;
      // Dogs trot ahead on the right; when the owner stands still they sniff around.
      const wob = this.frame * 0.013 + p.id;
      const ahead = moving ? (p.state === "route" ? -0.9 : 1.0) : 0.6 + Math.sin(wob) * 0.3;
      const side = moving ? 0.55 : 0.8 + Math.sin(wob * 1.6) * 0.3;
      const gx = ch.x + fx * ahead + fz * side;
      const gz = ch.z + fz * ahead - fx * side;
      const dx = gx - dog.x;
      const dz = gz - dog.z;
      const d = Math.hypot(dx, dz);
      const sp = Math.min(4.5, d * 3);
      if (d > 0.02) {
        const k = Math.min(1, (sp * dt) / d);
        dog.x += dx * k;
        dog.z += dz * k;
      }
      dog.speed = d > 0.15 ? sp : 0;
      const face = d > 0.15 ? Math.atan2(dx, dz) : moving ? h : dog.heading;
      dog.heading = dampAngle(dog.heading, face, 7, dt);
      if (near) {
        const fixed = { x: dog.x, z: dog.z };
        this.world.resolveCircle(fixed, DOG_R, 0.3);
        dog.x = fixed.x;
        dog.z = fixed.z;
      }
    }
    // The leash keeps the dog close to its owner.
    const lx = dog.x - ch.x;
    const lz = dog.z - ch.z;
    const l = Math.hypot(lx, lz);
    if (l > 1.9) {
      dog.x = ch.x + (lx / l) * 1.9;
      dog.z = ch.z + (lz / l) * 1.9;
    }
    let pushed = false;
    for (const v of vehicles) {
      const push = obbPush(v, dog.x, dog.z, DOG_R);
      if (push) {
        dog.x += push.x;
        dog.z += push.z;
        pushed = true;
      }
    }
    if (dt > 0 || pushed) {
      const y = isOnRoad(dog.x, dog.z) ? 0.02 : 0.16;
      const h = ch.heading;
      dog.sync(dt, y, ch.x + Math.cos(h) * 0.3 * s, ch.y + 0.72 * s, ch.z - Math.sin(h) * 0.3 * s, p.diveTimer <= 0);
    }
  }

  // ---------------------------------------------------------------- vehicle safety

  /** Dodges fast vehicles and enforces the hard rule that a vehicle never overlaps a person. Returns true if moved. */
  private keepClear(p: Ped, vehicles: Vehicle[], playerVehicle: Vehicle | null, near: boolean): boolean {
    const ch = p.ch;
    let moved = false;
    for (const v of vehicles) {
      const b = v.body;
      const dx = ch.x - b.x;
      const dz = ch.z - b.z;
      const sp = Math.hypot(b.vx, b.vz);
      const reach = b.spec.length / 2 + 1.5 + sp;
      if (dx * dx + dz * dz > reach * reach) continue;
      if (near && sp > 2.5 && p.diveTimer <= 0) {
        // Predict closest approach within the next second.
        const along = dx * b.vx + dz * b.vz;
        const t = Math.max(0, Math.min(1, along / (sp * sp)));
        const cx = b.x + b.vx * t - ch.x;
        const cz = b.z + b.vz * t - ch.z;
        if (along > 0 && cx * cx + cz * cz < (b.spec.width / 2 + 1.2) ** 2) {
          if (p.state === "sit") this.leaveSeat(p);
          // Dive sideways, away from the vehicle's path.
          const side = Math.sign(dx * b.vz - dz * b.vx) || 1;
          const nx = (b.vz / sp) * side;
          const nz = (-b.vx / sp) * side;
          p.offX += nx * 2.6;
          p.offZ += nz * 2.6;
          ch.x += nx * 2.6;
          ch.z += nz * 2.6;
          ch.heading = Math.atan2(nx, nz);
          ch.restartPose("dive");
          p.diveTimer = 0.9;
          p.waveTimer = 0;
          p.lookTimer = 0;
          moved = true;
          if (v === playerVehicle) this.onNearMiss?.(ch.x, ch.z);
        }
      }
      const push = obbPush(v, ch.x, ch.z, PED_R);
      if (push) {
        p.offX += push.x;
        p.offZ += push.z;
        ch.x += push.x;
        ch.z += push.z;
        moved = true;
        if (p.state === "sit") this.leaveSeat(p);
      }
    }
    return moved;
  }

  /** Stands up from a bench and walks off along the block. */
  private leaveSeat(p: Ped) {
    if (p.seat) p.seat.taken = null;
    p.seat = null;
    p.state = "loop";
    p.kind = "walker";
    p.ch.pose = "auto";
    p.inset = this.rng.range(1.2, 2.0);
    this.setBlock(p, p.block);
    p.t = loopParam(p.block, p.inset, p.ch.x, p.ch.z);
    const pos = loopPos(p.block, p.inset, p.t, tmpLoop);
    p.offX = p.ch.x - pos.x;
    p.offZ = p.ch.z - pos.z;
    p.x = pos.x;
    p.z = pos.z;
  }

  clear() {
    for (const p of this.peds) this.dispose(p);
    this.peds.length = 0;
  }
}

/** Minimum push (x, z) that moves a circle at (x, z) out of a vehicle's footprint box, or null. */
export function obbPush(v: Vehicle, x: number, z: number, r: number): Vec2 | null {
  const b = v.body;
  const dx = x - b.x;
  const dz = z - b.z;
  const hl = b.spec.length / 2 + r;
  const hw = b.spec.width / 2 + r;
  if (dx * dx + dz * dz > hl * hl + hw * hw) return null;
  const fx = b.forwardX;
  const fz = b.forwardZ;
  const lz = dx * fx + dz * fz;
  const lx = dx * fz - dz * fx;
  const ex = hw - Math.abs(lx);
  const ez = hl - Math.abs(lz);
  if (ex <= 0 || ez <= 0) return null;
  if (ex < ez) {
    const s = (Math.sign(lx) || 1) * (ex + 0.02);
    return { x: fz * s, z: -fx * s };
  }
  const s = (Math.sign(lz) || 1) * (ez + 0.02);
  return { x: fx * s, z: fz * s };
}
