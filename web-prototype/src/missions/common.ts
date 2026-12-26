import type { Game } from "../game";
import type { MissionStep } from "../gameplay/missionRunner";
import type { Marker, MarkerOptions } from "../gameplay/markers";
import { ROLE_INFO, type Role } from "../core/types";
import { dist } from "../core/math";
import { snapToRoad } from "../ai/roadGraph";
import { CELL, GRID, HALF, ROAD_W, describeLocation, type Block } from "../world/cityGen";
import type { Rng } from "../core/rng";
import type { Character } from "../entities/character";

export const VEHICLE_NAME: Record<Role, string> = { police: "police car", fire: "fire truck", medic: "ambulance" };

/** Collects cleanup callbacks for a mission. */
export class Scope {
  private fns: (() => void)[] = [];
  constructor(private g: Game) {}

  add(fn: () => void) {
    this.fns.push(fn);
  }

  marker(o: MarkerOptions): Marker {
    const m = this.g.markers.add(o);
    this.add(() => this.g.markers.remove(m));
    return m;
  }

  npc(c: Character): Character {
    this.add(() => this.g.removeNpc(c));
    return c;
  }

  run() {
    for (const fn of this.fns.reverse()) {
      try {
        fn();
      } catch (e) {
        console.error(e);
      }
    }
    this.fns = [];
  }
}

/** A curbside spot on a road between min and max distance from the player. */
export function pickRoadSpot(g: Game, rng: Rng, minD: number, maxD: number): { x: number; z: number; heading: number } {
  for (let i = 0; i < 60; i++) {
    const vertical = rng.chance(0.5);
    const line = rng.int(1, GRID - 1) * CELL - HALF;
    const along = rng.range(-HALF + 20, HALF - 20);
    const x = vertical ? line + ROAD_W / 2 - 2 : along;
    const z = vertical ? along : line - ROAD_W / 2 + 2;
    // Skip intersections.
    const fa = (((along + HALF) % CELL) + CELL) % CELL;
    if (fa < ROAD_W + 8 || fa > CELL - 8) continue;
    const d = dist(x, z, g.player.x, g.player.z);
    if (d < minD || d > maxD) continue;
    return { x, z, heading: vertical ? 0 : Math.PI / 2 };
  }
  return { x: g.player.x + 40, z: g.player.z, heading: 0 };
}

/** A point on a block's sidewalk (facing the road) between min and max distance. */
export function pickSidewalkSpot(g: Game, rng: Rng, minD: number, maxD: number, filter?: (b: Block) => boolean) {
  for (let i = 0; i < 80; i++) {
    const b = rng.pick(g.city.blocks);
    if (filter && !filter(b)) continue;
    const side = rng.int(0, 3);
    const t = rng.range(0.25, 0.75);
    const pts = [
      { x: b.x0 + (b.x1 - b.x0) * t, z: b.z0 + 1.4, nx: 0, nz: -1 },
      { x: b.x0 + (b.x1 - b.x0) * t, z: b.z1 - 1.4, nx: 0, nz: 1 },
      { x: b.x0 + 1.4, z: b.z0 + (b.z1 - b.z0) * t, nx: -1, nz: 0 },
      { x: b.x1 - 1.4, z: b.z0 + (b.z1 - b.z0) * t, nx: 1, nz: 0 },
    ];
    const p = pts[side];
    if (g.world.pointInsideBox(p.x, p.z)) continue;
    const d = dist(p.x, p.z, g.player.x, g.player.z);
    if (d < minD || d > maxD) continue;
    return { ...p, block: b, facing: Math.atan2(p.nx, p.nz) };
  }
  const b = g.city.blocks[0];
  return { x: b.x0 + 20, z: b.z0 + 1.4, nx: 0, nz: -1, block: b, facing: Math.PI };
}

export const where = (g: Game, x: number, z: number) => describeLocation(g.city, x, z);

/** Step: get into the given service vehicle. Sends one close by if yours is far away. */
export function getInVehicle(g: Game, role: Role): MissionStep<Game> {
  let mk: Marker | null = null;
  return {
    id: `get-${role}`,
    objective: () => (g.player.vehicle && g.player.vehicle.role !== role ? `Get out and switch to a ${VEHICLE_NAME[role]} ${ROLE_INFO[role].icon}` : `Get in the ${VEHICLE_NAME[role]} ${ROLE_INFO[role].icon}`),
    enter: () => {
      if (g.player.vehicle?.role === role) return;
      let v = g.nearestServiceVehicle(role);
      if (v !== g.player.vehicle && dist(v.x, v.z, g.player.x, g.player.z) > 90) {
        const p = snapToRoad(g.player.x, g.player.z);
        const vertical = p.z === g.player.z;
        const spot = vertical ? { x: p.x + 4.6, z: p.z + 12, heading: 0 } : { x: p.x + 12, z: p.z - 4.6, heading: Math.PI / 2 };
        v = g.spawnServiceVehicle(role, spot);
        g.toast(`📻 A ${VEHICLE_NAME[role]} was sent to you – it's parked nearby!`, "info", 4000);
      }
      mk = g.markers.add({ x: v.x, z: v.z, color: ROLE_INFO[role].color, icon: ROLE_INFO[role].icon, follow: () => ({ x: v.x, z: v.z }), radius: 3 });
    },
    update: () => (g.player.vehicle?.role === role ? "done" : undefined),
    exit: () => {
      g.markers.remove(mk);
      mk = null;
    },
  };
}

export interface DriveToOptions {
  id: string;
  text: string | (() => string);
  x: number;
  z: number;
  radius: number;
  color?: string;
  icon?: string;
  /** Require the player to be (almost) stopped. */
  stop?: boolean;
  /** Require being in a vehicle of this role. */
  role?: Role;
  /** Countdown in seconds (a function is evaluated when the step starts). */
  timer?: number | (() => number);
  onFootOk?: boolean;
}

/** Step: get to a location (GPS marker). */
export function driveTo(g: Game, o: DriveToOptions): MissionStep<Game> {
  let mk: Marker | null = null;
  return {
    id: o.id,
    objective: () => (o.role && g.player.vehicle?.role !== o.role && !o.onFootOk ? `Get back in your ${VEHICLE_NAME[o.role]}!` : typeof o.text === "function" ? o.text() : o.text),
    enter: (_c, r) => {
      mk = g.markers.add({ x: o.x, z: o.z, color: o.color ?? "#ffc531", icon: o.icon ?? "!", radius: Math.min(6, o.radius / 2) });
      if (o.timer) r.startTimer(typeof o.timer === "function" ? o.timer() : o.timer);
    },
    update: () => {
      const p = g.player;
      if (o.role && !o.onFootOk && p.vehicle?.role !== o.role) return;
      if (dist(p.x, p.z, o.x, o.z) > o.radius) return;
      if (o.stop && p.vehicle && Math.abs(p.vehicle.body.speed) > 2) return;
      return "done";
    },
    exit: (_c, r) => {
      g.markers.remove(mk);
      mk = null;
      if (o.timer) r.stopTimer();
    },
  };
}

/** Step: walk up to a character and press interact; resolves after an async conversation. */
export function talkTo(
  g: Game,
  o: { id: string; text: string; who: () => { x: number; z: number }; label: string; talk: () => Promise<void>; color?: string },
): MissionStep<Game> {
  let mk: Marker | null = null;
  let remove: (() => void) | null = null;
  let done = false;
  let talking = false;
  return {
    id: o.id,
    objective: () => (g.player.vehicle ? `${o.text} (get out of the vehicle first)` : o.text),
    enter: () => {
      done = false;
      talking = false;
      const p = o.who();
      mk = g.markers.add({ x: p.x, z: p.z, color: o.color ?? "#ffc531", icon: "💬", radius: 1.4, follow: o.who });
      remove = g.interactions.add({
        x: p.x,
        z: p.z,
        radius: 2.8,
        label: o.label,
        follow: o.who,
        priority: 2,
        enabled: () => !talking && !done,
        onUse: () => {
          talking = true;
          void o.talk().then(() => {
            done = true;
          });
        },
      });
    },
    update: () => (done ? "done" : undefined),
    exit: () => {
      g.markers.remove(mk);
      remove?.();
      mk = null;
    },
  };
}

/** Step that runs an action once and continues immediately. */
export function instant(id: string, fn: () => void): MissionStep<Game> {
  return { id, objective: "", enter: fn, update: () => "done" };
}
