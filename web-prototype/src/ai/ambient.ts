import type { Scene } from "@babylonjs/core";
import type { Mesh } from "@babylonjs/core";
import type { CollisionWorld } from "../physics/collision";
import { WATER_Z, WORLD_MAX_X, WORLD_MIN_X, type Block, type City } from "../world/cityGen";
import type { Vehicle } from "../entities/vehicle";
import { dampAngle, dist2, type Vec2 } from "../core/math";
import { Rng } from "../core/rng";
import { ThinPool, balloonMesh, birdMeshes, busStopMesh, duckMesh, motorboatMesh, planeMesh, sailboatMesh } from "./ambientMeshes";
import type { PedestrianSystem } from "./pedestrians";
import type { TrafficSystem } from "./traffic";

interface Bird {
  x: number;
  y: number;
  z: number;
  heading: number;
  /** Ground wander target. */
  tx: number;
  tz: number;
  flying: boolean;
  /** Flight: circle angle, radius, height, angular speed. */
  ang: number;
  rad: number;
  alt: number;
  w: number;
  flyTime: number;
  phase: number;
  hop: number;
  idle: number;
}

interface Flock {
  x: number;
  z: number;
  r: number;
  birds: Bird[];
  scared: number;
}

interface Duck {
  x: number;
  z: number;
  heading: number;
  tx: number;
  tz: number;
  scale: number;
  follow: Duck | null;
  phase: number;
}

interface Pond {
  block: Block;
  ducks: Duck[];
}

interface Mover {
  mesh: Mesh;
  cx: number;
  cz: number;
  rx: number;
  rz: number;
  y: number;
  ang: number;
  w: number;
  bob: number;
}

const FLOCK_RANGE = 140;
const POND_RANGE = 160;

/**
 * Ambient life that is not people or cars: pigeons that scatter when you come close, seagulls over the
 * harbour, duck families on park ponds, boats on the sea, a sightseeing plane and hot-air balloons.
 * Also wires pedestrians and traffic together (signals, bus stops, crossing people).
 */
export class AmbientLife {
  /** CPU time of the last update in ms. */
  lastMs = 0;
  private rng = new Rng(9090);
  private flocks: Flock[] = [];
  private ponds: Pond[] = [];
  private pigeonBody: ThinPool;
  private pigeonWings: ThinPool;
  private gullBody: ThinPool;
  private gullWings: ThinPool;
  private duckPool: ThinPool;
  private gulls: Bird[] = [];
  private boats: Mover[] = [];
  private sky: Mover[] = [];
  private t = 0;
  private gullCx = 0;

  constructor(
    scene: Scene,
    city: City,
    world: CollisionWorld,
    traffic: TrafficSystem,
    private peds: PedestrianSystem,
  ) {
    peds.signals = traffic.signals;
    peds.busStops = traffic.busStops;
    traffic.crossers = peds.crossers;

    // Bus stop signs.
    const stops = traffic.busStops;
    const signPool = new ThinPool(busStopMesh(scene), Math.max(1, stops.length));
    signPool.begin();
    for (const s of stops) {
      signPool.push(s.sx, 0.16, s.sz, s.heading + Math.PI / 2);
      world.addCircle({ x: s.sx, z: s.sz, r: 0.12 });
    }
    signPool.end();
    signPool.mesh.alwaysSelectAsActiveMesh = false;
    signPool.mesh.thinInstanceRefreshBoundingInfo(false);

    // Pigeon flocks near benches and on park lawns.
    for (const p of city.props) {
      if (p.kind !== "bench" || !this.rng.chance(0.45)) continue;
      this.flocks.push(this.makeFlock(p.x - Math.sin(p.rot) * 2.5, p.z - Math.cos(p.rot) * 2.5, this.rng.int(5, 10)));
    }
    for (const b of city.blocks) {
      if (b.district !== "park") continue;
      for (let k = 0; k < 2; k++) {
        const x = b.cx + this.rng.range(-35, 35);
        const z = b.cz + this.rng.range(-35, 35);
        if (b.pond && Math.hypot(x - b.pond.x, z - b.pond.z) < b.pond.r + 4) continue;
        this.flocks.push(this.makeFlock(x, z, this.rng.int(6, 12)));
      }
      if (b.pond) this.ponds.push({ block: b, ducks: [] });
    }
    const pigeon = birdMeshes(scene, "#8d939c", "#6f7680", 1);
    this.pigeonBody = new ThinPool(pigeon.bodies, 8 * 12);
    this.pigeonWings = new ThinPool(pigeon.wings, 8 * 12);
    const gull = birdMeshes(scene, "#f4f6f8", "#d8dde2", 1.6);
    this.gullBody = new ThinPool(gull.bodies, 10);
    this.gullWings = new ThinPool(gull.wings, 10);
    this.duckPool = new ThinPool(duckMesh(scene), 6 * 7);
    for (let i = 0; i < 8; i++) {
      this.gulls.push({
        x: 0, y: 0, z: 0, heading: 0, tx: 0, tz: 0, flying: true, ang: this.rng.range(0, 6.28), rad: this.rng.range(18, 45),
        alt: this.rng.range(16, 30), w: this.rng.range(0.25, 0.45) * (this.rng.chance(0.5) ? 1 : -1), flyTime: 0,
        phase: this.rng.range(0, 10), hop: 0, idle: 0,
      });
    }

    // Boats on the sea.
    const boatDefs: [Mesh, number][] = [
      [sailboatMesh(scene, "#f4f4f4", "#ffffff"), 3],
      [sailboatMesh(scene, "#1f4f8a", "#ffd23a"), -2.2],
      [motorboatMesh(scene, "#d23a2a"), 5.5],
      [motorboatMesh(scene, "#2a8a5a"), -4],
    ];
    const span = (WORLD_MAX_X - WORLD_MIN_X) / 2;
    boatDefs.forEach(([mesh, speed], i) => {
      const rx = span * this.rng.range(0.6, 0.95);
      this.boats.push({
        mesh, cx: this.rng.range(-200, 200), cz: WATER_Z - 45 - i * 32, rx, rz: 14 + i * 6,
        y: -1.05, ang: this.rng.range(0, 6.28), w: speed / rx, bob: this.rng.range(0, 6),
      });
    });

    // Sky: a sightseeing plane and hot-air balloons.
    this.sky.push({ mesh: planeMesh(scene), cx: 0, cz: 0, rx: 760, rz: 620, y: 170, ang: 0, w: 0.055, bob: 0 });
    const balloons = [["#ff5a4e", "#ffd23a", "#4fb3ff", "#7ed957"], ["#ff8ad8", "#ffffff", "#8a6cff", "#ffffff"]];
    balloons.forEach((cols, i) => {
      this.sky.push({ mesh: balloonMesh(scene, cols), cx: i ? 300 : -250, cz: i ? -150 : 220, rx: 650, rz: 420, y: 85 + i * 30, ang: i * 2.5, w: 0.0022 * (i ? -1 : 1), bob: i * 3 });
    });
    for (const m of [...this.boats, ...this.sky]) m.mesh.isPickable = false;
  }

  private makeFlock(x: number, z: number, n: number): Flock {
    const birds: Bird[] = [];
    for (let i = 0; i < n; i++) {
      const a = this.rng.range(0, Math.PI * 2);
      const r = this.rng.range(0, 2.5);
      birds.push({
        x: x + Math.sin(a) * r, y: 0.2, z: z + Math.cos(a) * r, heading: this.rng.range(0, 6.28), tx: x, tz: z, flying: false,
        ang: 0, rad: 0, alt: 0, w: 0, flyTime: 0, phase: this.rng.range(0, 10), hop: 0, idle: this.rng.range(0, 3),
      });
    }
    return { x, z, r: 2.8, birds, scared: 0 };
  }

  update(dt: number, px: number, pz: number, playerVehicle: Vehicle | null, view: Vec2) {
    const t0 = performance.now();
    this.t += dt;
    this.peds.view = view;
    this.updatePigeons(dt, px, pz, playerVehicle);
    this.updateGulls(dt, px);
    this.updateDucks(dt, px, pz);
    for (const b of this.boats) {
      b.ang += b.w * dt;
      const x = b.cx + Math.cos(b.ang) * b.rx;
      const z = b.cz + Math.sin(b.ang) * b.rz;
      const hx = -Math.sin(b.ang) * b.rx * Math.sign(b.w);
      const hz = Math.cos(b.ang) * b.rz * Math.sign(b.w);
      b.mesh.position.set(x, b.y + Math.sin(this.t * 1.3 + b.bob) * 0.08, z);
      b.mesh.rotation.set(Math.sin(this.t * 0.9 + b.bob) * 0.03, Math.atan2(hx, hz), Math.sin(this.t * 1.1 + b.bob) * 0.05);
    }
    for (const s of this.sky) {
      s.ang += s.w * dt;
      const x = s.cx + Math.cos(s.ang) * s.rx;
      const z = s.cz + Math.sin(s.ang) * s.rz;
      const hx = -Math.sin(s.ang) * s.rx * Math.sign(s.w);
      const hz = Math.cos(s.ang) * s.rz * Math.sign(s.w);
      s.mesh.position.set(x, s.y + Math.sin(this.t * 0.2 + s.bob) * 3, z);
      const isPlane = s.w > 0.01;
      s.mesh.rotation.set(0, isPlane ? Math.atan2(hx, hz) : this.t * 0.05, isPlane ? -0.25 : 0);
    }
    this.lastMs = performance.now() - t0;
  }

  private updatePigeons(dt: number, px: number, pz: number, playerVehicle: Vehicle | null) {
    this.pigeonBody.begin();
    this.pigeonWings.begin();
    const fast = playerVehicle && Math.abs(playerVehicle.body.speed) > 3;
    const scareR = playerVehicle ? (fast ? 16 : 9) : 4.5;
    const peds = this.peds.peds;
    for (const f of this.flocks) {
      if (dist2(f.x, f.z, px, pz) > FLOCK_RANGE * FLOCK_RANGE) {
        // Far away flocks settle back home instantly.
        if (f.scared > 0) {
          f.scared = 0;
          for (const b of f.birds) {
            b.flying = false;
            b.x = b.tx = f.x + this.rng.range(-2, 2);
            b.z = b.tz = f.z + this.rng.range(-2, 2);
            b.y = 0.2;
          }
        }
        continue;
      }
      if (this.pigeonBody.count + f.birds.length > this.pigeonBody.capacity) continue;
      let scare = dist2(f.x, f.z, px, pz) < scareR * scareR;
      if (!scare) {
        for (const p of peds) {
          const c = p.ch;
          if (c.speed > 2 && dist2(c.x, c.z, f.x, f.z) < 3.5 * 3.5) {
            scare = true;
            break;
          }
        }
      }
      if (scare) {
        if (f.scared <= 0) {
          for (const b of f.birds) {
            b.flying = true;
            b.ang = Math.atan2(b.x - f.x, b.z - f.z);
            b.rad = this.rng.range(6, 13);
            b.alt = this.rng.range(5, 12);
            b.w = this.rng.range(0.7, 1.1) * (this.rng.chance(0.5) ? 1 : -1);
            b.flyTime = 0;
          }
        }
        f.scared = this.rng.range(7, 11);
      } else if (f.scared > 0) f.scared -= dt;

      for (const b of f.birds) {
        b.phase += dt;
        if (b.flying) {
          b.flyTime += dt;
          b.ang += b.w * dt;
          if (f.scared <= 0) {
            // Glide down to a spot near home.
            const lx = b.tx;
            const lz = b.tz;
            const k = Math.min(1, dt * 0.9);
            const nx = b.x + (lx - b.x) * k;
            const nz = b.z + (lz - b.z) * k;
            b.heading = dampAngle(b.heading, Math.atan2(nx - b.x, nz - b.z), 6, dt);
            b.x = nx;
            b.z = nz;
            b.y += (0.2 - b.y) * Math.min(1, dt * 1.2);
            if (b.y < 0.35 && dist2(b.x, b.z, lx, lz) < 0.3) {
              b.flying = false;
              b.y = 0.2;
            }
          } else {
            const gx = f.x + Math.sin(b.ang) * b.rad;
            const gz = f.z + Math.cos(b.ang) * b.rad;
            const gy = Math.min(b.alt, 0.2 + b.flyTime * 4);
            const k = Math.min(1, dt * 2.5);
            const nx = b.x + (gx - b.x) * k;
            const nz = b.z + (gz - b.z) * k;
            if (Math.abs(nx - b.x) + Math.abs(nz - b.z) > 1e-4) b.heading = Math.atan2(nx - b.x, nz - b.z);
            b.x = nx;
            b.z = nz;
            b.y += (gy - b.y) * k;
            b.tx = f.x + this.rng.range(-f.r, f.r);
            b.tz = f.z + this.rng.range(-f.r, f.r);
          }
          const flap = Math.sin(b.phase * 22);
          this.pigeonBody.push(b.x, b.y, b.z, b.heading);
          this.pigeonWings.push(b.x, b.y + 0.02, b.z, b.heading, 1, flap * 1.4, 1);
        } else {
          // Strut, peck and hop around home.
          if (b.idle > 0) b.idle -= dt;
          else {
            const dx = b.tx - b.x;
            const dz = b.tz - b.z;
            const d = Math.hypot(dx, dz);
            if (d < 0.1) {
              b.tx = f.x + this.rng.range(-f.r, f.r);
              b.tz = f.z + this.rng.range(-f.r, f.r);
              b.idle = this.rng.range(0.5, 3);
            } else {
              const s = Math.min(d, 0.45 * dt);
              b.x += (dx / d) * s;
              b.z += (dz / d) * s;
              b.heading = dampAngle(b.heading, Math.atan2(dx, dz), 8, dt);
            }
          }
          const peck = b.idle > 0 ? Math.max(0, Math.sin(b.phase * 9)) * 0.03 : Math.abs(Math.sin(b.phase * 12)) * 0.025;
          this.pigeonBody.push(b.x, 0.2 + peck, b.z, b.heading);
          this.pigeonWings.push(b.x, 0.22 + peck, b.z, b.heading, 0.32, 0.25, 0.9);
        }
      }
    }
    this.pigeonBody.end();
    this.pigeonWings.end();
  }

  private updateGulls(dt: number, px: number) {
    this.gullBody.begin();
    this.gullWings.begin();
    // The gull flock drifts along the waterfront towards the player.
    this.gullCx += (Math.max(WORLD_MIN_X + 60, Math.min(WORLD_MAX_X - 60, px)) - this.gullCx) * Math.min(1, dt * 0.05);
    const cz = WATER_Z - 18;
    for (const g of this.gulls) {
      g.phase += dt;
      g.ang += g.w * dt;
      g.x = this.gullCx + Math.sin(g.ang) * g.rad;
      g.z = cz + Math.cos(g.ang) * g.rad * 0.6;
      g.y = g.alt + Math.sin(g.phase * 0.5) * 2;
      g.heading = g.ang + (g.w > 0 ? Math.PI / 2 : -Math.PI / 2);
      // Glide most of the time, flap now and then.
      const flapping = Math.sin(g.phase * 0.7) > 0.6;
      const flap = flapping ? Math.sin(g.phase * 12) : 0.25;
      this.gullBody.push(g.x, g.y, g.z, g.heading);
      this.gullWings.push(g.x, g.y + 0.03, g.z, g.heading, 1, flap * 1.3, 1);
    }
    this.gullBody.end();
    this.gullWings.end();
  }

  private updateDucks(dt: number, px: number, pz: number) {
    this.duckPool.begin();
    for (const p of this.ponds) {
      const pond = p.block.pond!;
      if (dist2(pond.x, pond.z, px, pz) > POND_RANGE * POND_RANGE) {
        p.ducks.length = 0;
        continue;
      }
      if (!p.ducks.length) {
        const mom = this.newDuck(pond.x, pond.z, 1, null);
        p.ducks.push(mom);
        let prev = mom;
        const kids = this.rng.int(2, 4);
        for (let i = 0; i < kids; i++) {
          const d = this.newDuck(pond.x, pond.z, 0.5, prev);
          p.ducks.push(d);
          prev = d;
        }
        const extra = this.rng.int(1, 2);
        for (let i = 0; i < extra; i++) p.ducks.push(this.newDuck(pond.x + this.rng.range(-4, 4), pond.z + this.rng.range(-4, 4), 1, null));
      }
      for (const d of p.ducks) {
        d.phase += dt;
        let tx = d.tx;
        let tz = d.tz;
        let speed = 0.45;
        if (d.follow) {
          // Ducklings paddle in a line behind their mum.
          const f = d.follow;
          tx = f.x - Math.sin(f.heading) * 0.55 * (f.scale + d.scale);
          tz = f.z - Math.cos(f.heading) * 0.55 * (f.scale + d.scale);
          speed = Math.min(1.2, Math.hypot(tx - d.x, tz - d.z) * 2);
        }
        const dx = tx - d.x;
        const dz = tz - d.z;
        const dd = Math.hypot(dx, dz);
        if (!d.follow && dd < 0.4) {
          const a = this.rng.range(0, Math.PI * 2);
          const r = this.rng.range(0, pond.r - 2.5);
          d.tx = pond.x + Math.sin(a) * r;
          d.tz = pond.z + Math.cos(a) * r;
        } else if (dd > 0.01) {
          const s = Math.min(dd, speed * dt);
          d.x += (dx / dd) * s;
          d.z += (dz / dd) * s;
          d.heading = dampAngle(d.heading, Math.atan2(dx, dz), 2.5, dt);
        }
        // Keep inside the pond.
        const ex = d.x - pond.x;
        const ez = d.z - pond.z;
        const e = Math.hypot(ex, ez);
        if (e > pond.r - 1) {
          d.x = pond.x + (ex / e) * (pond.r - 1);
          d.z = pond.z + (ez / e) * (pond.r - 1);
        }
        const s = d.scale;
        this.duckPool.push(d.x, 0.2 + Math.sin(d.phase * 2) * 0.015, d.z, d.heading, s, s, s);
      }
    }
    this.duckPool.end();
  }

  private newDuck(x: number, z: number, scale: number, follow: Duck | null): Duck {
    return { x, z, heading: this.rng.range(0, 6.28), tx: x, tz: z, scale, follow, phase: this.rng.range(0, 6) };
  }

  /** Total number of ambient animals and movers currently simulated (for stats). */
  get count(): number {
    return this.pigeonBody.count + this.gullBody.count + this.duckPool.count + this.boats.length + this.sky.length;
  }
}
