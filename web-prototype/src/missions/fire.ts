import { Color3, Mesh, MeshBuilder, StandardMaterial } from "@babylonjs/core";
import type { Game } from "../game";
import type { MissionDef, MissionStep } from "../gameplay/missionRunner";
import type { Character } from "../entities/character";
import { randomLook } from "../entities/character";
import { FireSim } from "../gameplay/fireSim";
import { Rng } from "../core/rng";
import { dist, headingTo } from "../core/math";
import { Scope, driveTo, getInVehicle, where } from "./common";
import { edgeDistance, frontDepth } from "../gameplay/missionRules";
import type { Building } from "../world/cityGen";

/** Front point of a building (side facing the nearest road). */
export function buildingFront(g: Game, b: Building) {
  const blk = g.city.blocks[b.block];
  const dx = b.x - blk.cx;
  const dz = b.z - blk.cz;
  if (Math.abs(dx) > Math.abs(dz)) {
    const sx = Math.sign(dx) || 1;
    return { x: b.x + sx * (b.w / 2), z: b.z, nx: sx, nz: 0 };
  }
  const sz = Math.sign(dz) || 1;
  return { x: b.x, z: b.z + sz * (b.d / 2), nx: 0, nz: sz };
}

export function pickFireBuilding(g: Game, rng: Rng, minD = 220, maxD = 650): Building {
  // The burning wall must face a street so the truck and the hose can reach it.
  const streetFacing = (b: Building) => {
    const f = buildingFront(g, b);
    return edgeDistance(f.x, f.z, g.city.blocks[b.block]) < 10;
  };
  const list = g.city.buildings.filter((b) => {
    if (!b.flammable || b.h > 26) return false;
    const d = dist(b.x, b.z, g.player.x, g.player.z);
    return d > minD && d < maxD && streetFacing(b);
  });
  return list.length ? rng.pick(list) : rng.pick(g.city.buildings.filter((b) => b.flammable));
}

export function fireSteps(g: Game, s: Scope, building: Building, stats: { time: number; neighbourHit: boolean }): MissionStep<Game>[] {
  const front = buildingFront(g, building);
  const sim = new FireSim(building.id * 13 + 7, { growRate: 0.06, spreadRate: 0.035, spreadRadius: 6.5 });
  sim.addBuilding(building, 2);
  const neighbours = g.city.buildings
    .filter((o) => o.id !== building.id && o.flammable && dist(o.x, o.z, building.x, building.z) < Math.max(building.w, building.d) + 18)
    .slice(0, 2);
  for (const n of neighbours) sim.addBuilding(n, 2);
  // Only keep flames a firefighter can reach from the street (no hidden back walls behind other buildings).
  sim.keepCells((c) => frontDepth(c.x, c.z, front) > -14);
  sim.igniteNear(building.id, front.x, front.z, 4);
  const parkedGrow = sim.growRate;
  const parkedSpread = sim.spreadRate;
  sim.growRate = 0;
  sim.spreadRate = 0;

  let hydrant = { x: front.x + front.nx * 8, z: front.z + front.nz * 8 };
  let best = Infinity;
  for (const p of g.city.props) {
    if (p.kind !== "hydrant") continue;
    const d = dist(p.x, p.z, front.x, front.z);
    if (d < best) {
      best = d;
      hydrant = { x: p.x, z: p.z };
    }
  }
  const useTruck = best > 60;
  let connected = false;

  return [
    {
      id: "fire-start",
      objective: "",
      enter: () => {
        g.fire = sim;
        s.add(() => {
          if (g.fire === sim) g.fire = null;
          g.hose = null;
          g.missionHud = null;
        });
      },
      update: () => "done",
    },
    getInVehicle(g, "fire"),
    driveTo(g, {
      id: "drive-fire",
      text: () => `Drive to the fire at ${where(g, front.x, front.z)}! Use your siren 🚨`,
      x: front.x + front.nx * 10,
      z: front.z + front.nz * 10,
      radius: 32,
      color: "#ff4b2b",
      icon: "🔥",
      role: "fire",
    }),
    {
      id: "connect",
      objective: () => (useTruck ? "Get out and grab the hose from your fire truck" : "Get out and connect your hose to the red fire hydrant"),
      enter: () => {
        sim.growRate = parkedGrow;
        sim.spreadRate = parkedSpread;
        const truck = g.player.vehicle ?? g.nearestServiceVehicle("fire");
        const at = () => (useTruck ? { x: truck.x - truck.body.forwardX * 4.5, z: truck.z - truck.body.forwardZ * 4.5 } : hydrant);
        const mk = s.marker({ x: at().x, z: at().z, color: "#4aa3ff", icon: "💧", radius: 1.2, follow: at });
        const remove = g.interactions.add({
          x: at().x,
          z: at().z,
          follow: at,
          radius: 2.6,
          priority: 3,
          label: useTruck ? "Grab the hose" : "Connect the hose to the hydrant",
          enabled: () => !connected,
          onUse: () => {
            const p = at();
            connected = true;
            // Long enough to reach the burning wall from wherever the hose is connected.
            g.hose = { x: p.x, y: 0.7, z: p.z, length: Math.max(42, dist(p.x, p.z, front.x, front.z) + 25) };
            g.audio.play("click");
            g.markers.remove(mk);
          },
        });
        s.add(remove);
      },
      update: (_c, dt) => {
        stats.time += dt;
        return connected ? "done" : undefined;
      },
    },
    {
      id: "extinguish",
      objective: () => `Hold <span class="key">${g.hud.key("use")}</span> and aim at the flames to spray water! 💦`,
      update: (_c, dt) => {
        stats.time += dt;
        const total = sim.cells.length;
        const lit = sim.litCount();
        const neighbourLit = neighbours.reduce((n, b) => n + sim.litCount(b.id), 0);
        if (neighbourLit > 0) stats.neighbourHit = true;
        g.missionHud = {
          text: `🔥 Fire left: ${lit} flames${neighbourLit ? ` • ⚠ Spreading to the neighbours!` : ""}`,
          meter: { value: Math.min(1, sim.totalIntensity() / Math.max(1, total * 0.35)), color: "linear-gradient(90deg,#ffb020,#ff3b1f)" },
        };
        if (neighbourLit > 8) return { fail: "The fire spread too far" };
        if (sim.isOut) {
          g.missionHud = null;
          return "done";
        }
      },
      exit: () => {
        g.hose = null;
        if (g.fire === sim) g.fire = null;
      },
    },
  ];
}

export function fireMission(g: Game, seed: number, building?: Building): MissionDef<Game> {
  const s = new Scope(g);
  const rng = new Rng(seed);
  const b = building ?? pickFireBuilding(g, rng);
  const stats = { time: 0, neighbourHit: false };
  return {
    id: "fire-building",
    title: "Building Fire!",
    role: "fire",
    xp: 180,
    steps: fireSteps(g, s, b, stats),
    cleanup: () => s.run(),
    bonuses: () => [
      { xp: stats.time < 100 ? 50 : 0, reason: "Speedy firefighter" },
      { xp: stats.neighbourHit ? 0 : 40, reason: "Saved the neighbours" },
    ],
  };
}

function makeCat(g: Game): Mesh {
  const parts: Mesh[] = [];
  const body = MeshBuilder.CreateSphere("cat-body", { diameter: 0.5, segments: 8 }, g.scene);
  body.scaling.set(0.8, 0.75, 1.2);
  body.bakeCurrentTransformIntoVertices();
  parts.push(body);
  const head = MeshBuilder.CreateSphere("cat-head", { diameter: 0.34, segments: 8 }, g.scene);
  head.position.set(0, 0.22, 0.3);
  head.bakeCurrentTransformIntoVertices();
  parts.push(head);
  for (const sx of [-1, 1]) {
    const ear = MeshBuilder.CreateCylinder("ear", { height: 0.14, diameterTop: 0, diameterBottom: 0.1, tessellation: 4 }, g.scene);
    ear.position.set(sx * 0.09, 0.42, 0.3);
    ear.bakeCurrentTransformIntoVertices();
    parts.push(ear);
  }
  const tail = MeshBuilder.CreateCylinder("tail", { height: 0.5, diameter: 0.07, tessellation: 6 }, g.scene);
  tail.rotation.x = -0.8;
  tail.position.set(0, 0.2, -0.45);
  tail.bakeCurrentTransformIntoVertices();
  parts.push(tail);
  const cat = Mesh.MergeMeshes(parts, true)!;
  const m = new StandardMaterial("cat-mat", g.scene);
  m.diffuseColor = Color3.FromHexString("#f29a3a");
  m.emissiveColor = Color3.FromHexString("#3a1f05");
  cat.material = m;
  return cat;
}

export type RescueKind = "cat" | "people";

export function rescueSteps(g: Game, s: Scope, rng: Rng, kind: RescueKind, tutorial: boolean): MissionStep<Game>[] {
  let target = { x: 0, y: 0, z: 0 };
  let base = { x: 0, z: 0 };
  let helper: Character | null = null;
  let victim: Character | null = null;
  let cat: Mesh | null = null;
  let rescued = false;
  const catName = rng.pick(["Whiskers", "Mittens", "Tiger", "Luna"]);

  if (kind === "cat") {
    // Trees close to the street, so the fire truck can park within ladder range.
    const parkTrees = g.city.trees.filter((t) => {
      const b = g.city.blocks.find((bl) => t.x > bl.x0 && t.x < bl.x1 && t.z > bl.z0 && t.z < bl.z1);
      return b && (b.district === "park" || b.district === "suburbs") && edgeDistance(t.x, t.z, b) < 7 && dist(t.x, t.z, g.player.x, g.player.z) > 150;
    });
    const t = parkTrees.length ? rng.pick(parkTrees) : g.city.trees[0];
    target = { x: t.x + 0.6, y: (t.kind === 1 ? 6.5 : 5.4) * t.s, z: t.z };
    base = { x: t.x, z: t.z };
  } else {
    const list = g.city.buildings.filter((b) => {
      if ((b.kind !== "shop" && b.kind !== "office") || b.h <= 10 || b.h >= 22 || dist(b.x, b.z, g.player.x, g.player.z) <= 200) return false;
      const f = buildingFront(g, b);
      return edgeDistance(f.x, f.z, g.city.blocks[b.block]) < 10;
    });
    const b = list.length ? rng.pick(list) : g.city.buildings.find((x) => x.kind === "shop")!;
    const f = buildingFront(g, b);
    const floorY = Math.min(b.h - 3, 9.6);
    target = { x: f.x + f.nx * 1.2, y: floorY + 1, z: f.z + f.nz * 1.2 };
    base = { x: f.x + f.nx * 1, z: f.z + f.nz * 1 };
  }

  const truckOk = () => {
    const v = g.player.vehicle;
    return v?.model === "fire" && dist(v.x, v.z, base.x, base.z) < 15;
  };

  return [
    {
      id: "rescue-setup",
      objective: "",
      enter: () => {
        if (kind === "cat") {
          cat = makeCat(g);
          cat.position.set(target.x, target.y - 0.3, target.z);
          s.add(() => cat?.dispose());
          // The kid waits on open ground next to the tree (never inside a house).
          const spots = [[3, 3], [-3, 3], [3, -3], [-3, -3], [0, 3.5], [3.5, 0]];
          const [ox, oz] = spots.find(([dx, dz]) => !g.world.pointInsideBox(base.x + dx, base.z + dz)) ?? spots[0];
          helper = s.npc(g.spawnNpc(randomLook(rng, true), base.x + ox, base.z + oz, 0, "wave"));
        } else {
          const slab = MeshBuilder.CreateBox("balcony", { width: 3, height: 0.25, depth: 1.6 }, g.scene);
          slab.position.set(target.x, target.y - 1.1, target.z);
          const m = new StandardMaterial("balcony-mat", g.scene);
          m.diffuseColor = Color3.FromHexString("#cfcac2");
          slab.material = m;
          s.add(() => slab.dispose());
          victim = s.npc(g.spawnNpc(randomLook(rng), target.x, target.z, 0, "wave"));
          victim.y = target.y - 1;
        }
      },
      update: () => "done",
    },
    getInVehicle(g, "fire"),
    driveTo(g, {
      id: "drive-rescue",
      text: () => (kind === "cat" ? `Drive to the park at ${where(g, base.x, base.z)} – a cat is stuck in a tree!` : `People are stuck on a balcony at ${where(g, base.x, base.z)}!`),
      x: base.x,
      z: base.z,
      radius: 30,
      color: "#ff4b2b",
      icon: kind === "cat" ? "🐱" : "🆘",
      role: "fire",
    }),
    {
      id: "park-truck",
      objective: () =>
        g.player.vehicle?.model !== "fire"
          ? "Get back in your fire truck 🚒"
          : "Park your fire truck right next to the " + (kind === "cat" ? "tree" : "building") + " and stop",
      enter: () => {
        s.marker({ x: base.x, z: base.z, color: "#ff4b2b", icon: "🪜", radius: 5 });
        g.ladderAllowed = true;
        s.add(() => {
          g.ladderAllowed = false;
          g.ladderMode = false;
          g.missionHud = null;
        });
        if (victim) victim.y = target.y - 1;
      },
      update: () => {
        const v = g.player.vehicle;
        if (truckOk() && Math.abs(v!.body.speed) < 1) return "done";
        if (v?.model === "fire") g.missionHud = { text: `Distance: ${Math.round(dist(v.x, v.z, base.x, base.z))} m (get within 15 m)` };
      },
      exit: () => {
        g.missionHud = null;
        if (tutorial) g.toast(`🪜 Press ${g.hud.key("use")} to control the ladder!`, "info", 5000);
      },
    },
    {
      id: "ladder",
      objective: () =>
        g.ladderMode
          ? `A/D turn • W/S raise • <span class="key">${g.hud.key("sprint")}</span> extend • <span class="key">${g.hud.key("handbrake")}</span> retract – reach the ${kind === "cat" ? catName : "people"}!`
          : `Press <span class="key">${g.hud.key("use")}</span> to use the ladder`,
      update: () => {
        const v = g.player.vehicle;
        if (!truckOk()) {
          g.missionHud = { text: "Move the truck closer and stop" };
          return;
        }
        const tip = v!.ladderTip();
        const d = Math.hypot(tip.x - target.x, tip.y - target.y, tip.z - target.z);
        g.missionHud = { text: d < 2.2 ? `✅ Close enough! Press ${g.hud.key("interact")} to rescue!` : `Ladder tip distance: ${d.toFixed(1)} m` };
        if (d < 2.2 && g.input.pressed("interact")) {
          rescued = true;
          if (cat) cat.setEnabled(false);
          if (victim) victim.setVisible(false);
          g.audio.play(kind === "cat" ? "meow" : "success");
          g.toast(kind === "cat" ? `🐱 You've got ${catName}!` : "🙌 Everyone is on the ladder!", "good");
          return "done";
        }
      },
    },
    {
      id: "lower",
      objective: () => `Lower the ladder (<span class="key">${g.hud.key("handbrake")}</span> retract, S lower)`,
      update: () => {
        const v = g.player.vehicle;
        g.missionHud = null;
        if (v && v.model === "fire" && v.ladderExtend < 0.12 && v.ladderPitch < 0.25) {
          g.ladderMode = false;
          return "done";
        }
      },
    },
    {
      id: "handover",
      objective: "",
      enter: () => {
        const v = g.player.vehicle;
        if (kind === "cat" && cat && helper) {
          cat.setEnabled(true);
          cat.position.set(helper.x + 0.6, 0.2, helper.z);
          helper.heading = headingTo(helper.x, helper.z, g.player.x, g.player.z);
          void g.say("Kid", `${catName}! You're safe! Thank you, firefighter! 🐱💕`, [{ label: "Meow! 😺", value: 0 }]);
        } else if (victim && v) {
          victim.setVisible(true);
          victim.y = 0.16;
          victim.x = v.x + Math.cos(v.heading) * 2.4;
          victim.z = v.z - Math.sin(v.heading) * 2.4;
          void g.say("Rescued person", "Thank you so much! That ladder ride was a little scary, but you were amazing! 🙌", [{ label: "You're safe now! 😊", value: 0 }]);
        }
      },
      update: () => (rescued ? "done" : undefined),
    },
  ];
}

export function rescueMission(g: Game, seed: number, kind: RescueKind, story = false): MissionDef<Game> {
  const s = new Scope(g);
  const rng = new Rng(seed);
  return {
    id: story ? "story-2" : `fire-rescue-${kind}`,
    title: story ? "Here, Kitty Kitty!" : kind === "cat" ? "Cat Up a Tree!" : "Balcony Rescue!",
    role: "fire",
    xp: story ? 220 : 160,
    story,
    steps: rescueSteps(g, s, rng, kind, story),
    cleanup: () => s.run(),
  };
}
