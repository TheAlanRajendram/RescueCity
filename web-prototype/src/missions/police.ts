import type { Game } from "../game";
import type { MissionDef, MissionStep } from "../gameplay/missionRunner";
import type { AiState } from "../ai/traffic";
import type { Vehicle } from "../entities/vehicle";
import type { Character } from "../entities/character";
import { randomLook } from "../entities/character";
import { Rng } from "../core/rng";
import { dist, dampAngle, headingTo } from "../core/math";
import { Scope, getInVehicle, talkTo, where, driveTo } from "./common";

/** Spawns a car that drives away from the player and must be stopped. */
export function pursuitSteps(g: Game, s: Scope, rng: Rng, stats: { bumps: number; spikesHit: boolean }): MissionStep<Game>[] {
  let suspect: Vehicle | null = null;
  let driver: Character | null = null;
  let lost = 0;
  let stopped = 0;
  return [
    getInVehicle(g, "police"),
    {
      id: "spawn-suspect",
      objective: "",
      enter: () => {
        const edge =
          g.traffic.randomEdgeNear(g.player.x, g.player.z, 110, 220) ?? g.traffic.randomEdgeNear(g.player.x, g.player.z, 60, 400)!;
        suspect = g.traffic.spawnOnEdge(edge[0], edge[1], 0.5, "sedan", rng.pick(["#d62d20", "#f2c230", "#6b3fa0"]), "flee");
        suspect.persistent = true;
        suspect.tag = "suspect";
        g.traffic.makeFlee(suspect);
        // A bit slower than the AI default so young players can keep up.
        (suspect.ai as AiState).cruise = 22;
        g.pursuitTarget = suspect;
        g.spikesLeft = g.spikeCapacity;
        g.onPursuitBump = (strength) => {
          const ai = suspect!.ai as AiState;
          ai.will -= strength * 5;
          ai.slowTimer = 1.2;
          stats.bumps++;
          if (strength >= 12) stats.spikesHit = true;
        };
        s.marker({ x: suspect.x, z: suspect.z, color: "#ff3b3b", icon: "!", radius: 3, follow: () => (suspect ? { x: suspect.x, z: suspect.z } : null) });
        s.add(() => {
          g.pursuitTarget = null;
          g.onPursuitBump = null;
          g.clearSpikes();
          g.missionHud = null;
          if (suspect && !suspect.disposed) {
            // Let the traffic system despawn it once out of sight; calm it down if the chase was cancelled.
            suspect.persistent = false;
            suspect.tag = null;
            const ai = suspect.ai as AiState;
            if (ai.mode === "flee") {
              ai.mode = "traffic";
              ai.cruise = 10;
            }
          }
        });
        g.audio.play("radio");
        g.toast(`📻 "All units: a car is speeding near ${where(g, suspect.x, suspect.z)}!"`, "info", 4500);
      },
      update: () => "done",
    },
    {
      id: "chase",
      objective: () => `Stop the speeding car! Bump it or press <span class="key">${g.hud.key("spikes")}</span> to put spike strips ahead of it.`,
      enter: (_c, r) => {
        lost = 0;
        stopped = 0;
        void r;
      },
      update: (_c, dt) => {
        const sv = suspect!;
        if (sv.disposed) return { fail: "The speeding car got away" };
        const ai = sv.ai as AiState;
        const d = dist(sv.x, sv.z, g.player.x, g.player.z);
        if (d > 330) lost += dt;
        else lost = Math.max(0, lost - dt * 2);
        if (lost > 12) return { fail: "The speeding car got away" };
        if (sv.body.tireHealth < 0.5) ai.will -= dt * 7;
        // Staying close on their tail with the siren on slowly convinces the driver to give up.
        if (d < 40) ai.will -= dt * (g.player.vehicle?.sirenOn ? 2 : 1);
        if (Math.abs(sv.body.speed) < 1.2 && d < 25) stopped += dt;
        else stopped = Math.max(0, stopped - dt);
        g.missionHud = {
          text: lost > 0 ? `⚠ Don't lose them! ${Math.ceil(12 - lost)}s` : `Distance: ${Math.round(d)} m`,
          meter: { value: Math.max(0, ai.will) / 100, color: "linear-gradient(90deg,#ff3b3b,#ffb020)" },
        };
        if (ai.will <= 0 || stopped > 2.5) {
          ai.surrendered = true;
          g.missionHud = null;
          g.toast("🛑 The driver gives up!", "good");
          return "done";
        }
      },
    },
    {
      id: "spawn-driver",
      objective: "",
      enter: () => {
        const sv = suspect!;
        const rx = Math.cos(sv.heading);
        const rz = -Math.sin(sv.heading);
        // Driver's side, unless the car stopped against a wall there.
        const side = g.world.pointInsideBox(sv.x - rx * 2.2, sv.z - rz * 2.2) ? -1 : 1;
        driver = s.npc(g.spawnNpc(randomLook(rng), sv.x - side * rx * 2.2, sv.z - side * rz * 2.2, sv.heading - (side * Math.PI) / 2, "handsUp"));
      },
      update: () => "done",
    },
    talkTo(g, {
      id: "arrest",
      text: "Walk up to the driver and talk to them",
      label: "Talk to the driver",
      who: () => ({ x: driver!.x, z: driver!.z }),
      talk: async () => {
        driver!.heading = headingTo(driver!.x, driver!.z, g.player.x, g.player.z);
        await g.say("Driver", "Okay, okay! I'm sorry, officer. I was in a hurry and drove way too fast…", [
          { label: "Speeding is dangerous! You're coming with me to the station.", value: 0 },
          { label: "Someone could have been hurt. You'll get a very big ticket!", value: 1 },
        ]);
        await g.say("Driver", "You're right. I'll drive slowly from now on. Promise!", [{ label: "Good. Thank you for being honest.", value: 0 }]);
        g.audio.play("ticket");
      },
    }),
  ];
}

export function pursuitMission(g: Game, seed: number): MissionDef<Game> {
  const s = new Scope(g);
  const rng = new Rng(seed);
  const stats = { bumps: 0, spikesHit: false };
  return {
    id: "police-pursuit",
    title: "Stop the Speeder!",
    role: "police",
    xp: 160,
    steps: pursuitSteps(g, s, rng, stats),
    cleanup: () => s.run(),
    bonuses: () => [
      { xp: stats.spikesHit ? 40 : 0, reason: "Spike strip pro" },
      { xp: stats.bumps <= 2 ? 30 : 0, reason: "Clean stop" },
    ],
  };
}

/** Find a speeding car with the radar, pull it over and write a ticket. */
export function patrolSteps(g: Game, s: Scope, rng: Rng, tutorial: boolean): MissionStep<Game>[] {
  let speeder: Vehicle | null = null;
  let still = 0;
  const steps: MissionStep<Game>[] = [getInVehicle(g, "police")];
  if (tutorial) {
    steps.push({
      id: "tutorial-drive",
      objective: () => `Drive with <span class="key">${g.hud.key("forward")}</span><span class="key">${g.hud.key("left")}</span><span class="key">${g.hud.key("back")}</span><span class="key">${g.hud.key("right")}</span>. Turn on your siren with <span class="key">${g.hud.key("siren")}</span>!`,
      update: () => (g.player.vehicle?.sirenOn ? "done" : undefined),
      exit: () => g.toast("🚨 Great! Cars pull over when they hear your siren. Turn it off again for now.", "good", 5000),
    });
  }
  steps.push(
    {
      id: "spawn-speeder",
      objective: "",
      enter: () => {
        const edge = g.traffic.randomEdgeNear(g.player.x, g.player.z, 140, 260) ?? g.traffic.randomEdgeNear(g.player.x, g.player.z, 60, 400)!;
        speeder = g.traffic.spawnOnEdge(edge[0], edge[1], 0.4, rng.pick(["hatch", "sedan", "pickup"]), rng.pick(["#e86f1c", "#2c8c4a", "#9fd0e8"]));
        speeder.persistent = true;
        speeder.tag = "speeder";
        s.marker({ x: speeder.x, z: speeder.z, color: "#ffb020", icon: "!", radius: 3, follow: () => (speeder ? { x: speeder.x, z: speeder.z } : null) });
        s.add(() => {
          if (speeder && !speeder.disposed) {
            speeder.persistent = false;
            speeder.tag = null;
            const ai = speeder.ai as AiState;
            ai.mode = "traffic";
            ai.pullTarget = undefined;
          }
          g.missionHud = null;
        });
        g.audio.play("radio");
        g.toast(`📻 "A car is driving too fast near ${where(g, speeder.x, speeder.z)}."`, "info", 4500);
      },
      update: () => "done",
    },
    {
      id: "catch-up",
      objective: "Catch up with the speeding car (follow the GPS). Your 📡 radar shows its speed.",
      update: () => {
        if (speeder!.disposed) return { fail: "The speeding car drove out of the city" };
        const d = dist(speeder!.x, speeder!.z, g.player.x, g.player.z);
        if (d > 500) return { fail: "The speeding car drove out of the city" };
        g.missionHud = { text: `Distance: ${Math.round(d)} m` };
        return d < 45 ? "done" : undefined;
      },
    },
    {
      id: "pull-over",
      objective: () => `Get behind the car and turn on your siren <span class="key">${g.hud.key("siren")}</span> to pull it over`,
      update: () => {
        const sp = speeder!;
        if (sp.disposed) return { fail: "The speeding car got away" };
        const v = g.player.vehicle;
        const d = dist(sp.x, sp.z, g.player.x, g.player.z);
        if (d > 400) return { fail: "The speeding car got away" };
        g.missionHud = { text: `Distance: ${Math.round(d)} m` };
        if (v?.sirenOn && d < 35) {
          g.traffic.pullOver(sp);
          sp.tag = "pulledOver";
          g.toast("🚗 The driver is pulling over.", "info");
          return "done";
        }
      },
    },
    {
      id: "wait-stop",
      objective: "Wait for the car to stop at the side of the road",
      enter: () => {
        still = 0;
      },
      update: (_c, dt, r) => {
        const sp = speeder!;
        if (sp.disposed) return { fail: "The speeding car got away" };
        // Safety net: if the car can't find a spot to pull over, it simply stops where it is.
        if (r.stepElapsed > 8) (sp.ai as AiState).surrendered = true;
        if (Math.abs(sp.body.speed) < 1) still += dt;
        else still = 0;
        return still > 0.8 ? "done" : undefined;
      },
      exit: () => {
        g.missionHud = null;
        const ai = speeder!.ai as AiState;
        ai.surrendered = true;
      },
    },
    talkTo(g, {
      id: "ticket",
      text: "Get out and walk to the driver's window",
      label: "Talk to the driver",
      who: () => {
        const sp = speeder!;
        return { x: sp.x - Math.cos(sp.heading) * 1.8, z: sp.z + Math.sin(sp.heading) * 1.8 };
      },
      talk: async () => {
        const kmh = rng.int(72, 85);
        const choice = await g.say("Driver", `Hello officer! Um… was I going a little bit too fast?`, [
          { label: `Yes! You were going ${kmh} km/h in a 50 zone. Here is a ticket.`, value: "ticket" },
          { label: "Yes, but I'll give you a warning this time. Please slow down!", value: "warning" },
        ]);
        g.audio.play("ticket");
        await g.say(
          "Driver",
          choice === "ticket" ? "Oh no… You're right. I'll be more careful. Thank you, officer." : "Thank you, officer! I'll drive slowly from now on.",
          [{ label: "Drive safely! 👋", value: 0 }],
        );
      },
    }),
  );
  return steps;
}

export function patrolMission(g: Game, seed: number, story = false): MissionDef<Game> {
  const s = new Scope(g);
  const rng = new Rng(seed);
  return {
    id: story ? "story-1" : "police-patrol",
    title: story ? "First Day on the Job" : "Speed Patrol",
    role: "police",
    xp: story ? 200 : 120,
    story,
    steps: patrolSteps(g, s, rng, story),
    cleanup: () => s.run(),
  };
}

const LOST = [
  { name: "Mia", kind: "child", who: "her mom", clue: "She loves ducks – she might be near the water!", parentLook: "#e74c3c" },
  { name: "Leo", kind: "child", who: "his dad", clue: "He was chasing butterflies near the big trees.", parentLook: "#3498db" },
  { name: "Grandpa Joe", kind: "grandpa", who: "his granddaughter", clue: "He likes to feed the birds on a quiet bench.", parentLook: "#9b59b6" },
];

/** Find a lost person in a park and bring them back. */
export function lostMission(g: Game, seed: number): MissionDef<Game> {
  const s = new Scope(g);
  const rng = new Rng(seed);
  const info = rng.pick(LOST);
  const parks = g.city.blocks.filter((b) => b.district === "park");
  const park = parks.slice().sort((a, b) => dist(a.cx, a.cz, g.player.x, g.player.z) - dist(b.cx, b.cz, g.player.x, g.player.z))[rng.int(0, Math.min(3, parks.length - 1))];
  const meet = { x: park.cx + rng.range(-20, 20), z: park.z0 + 1.6 };
  let target = { x: park.cx, z: park.cz };
  for (let i = 0; i < 30; i++) {
    const x = park.x0 + rng.range(10, park.x1 - park.x0 - 10);
    const z = park.z0 + rng.range(25, park.z1 - park.z0 - 10);
    if (park.pond && dist(x, z, park.pond.x, park.pond.z) < park.pond.r + 2) continue;
    if (g.world.pointInsideBox(x, z)) continue;
    target = { x, z };
    break;
  }
  let parent: Character | null = null;
  let lost: Character | null = null;
  let following = false;
  let riding = false;
  const area = { x: target.x + rng.range(-12, 12), z: target.z + rng.range(-12, 12) };
  return {
    id: "police-lost",
    title: `Find ${info.name}!`,
    role: "police",
    xp: 170,
    steps: [
      {
        id: "spawn",
        objective: "",
        enter: () => {
          parent = s.npc(g.spawnNpc({ ...randomLook(rng), shirt: info.parentLook }, meet.x, meet.z, Math.PI, "wave"));
          const look = randomLook(rng, info.kind === "child");
          if (info.kind === "grandpa") Object.assign(look, { hair: "#dddddd", scale: 0.95, shirt: "#8d6e63" });
          lost = s.npc(g.spawnNpc(look, target.x, target.z, rng.range(0, 6), info.kind === "child" ? "sit" : "auto"));
        },
        update: () => "done",
      },
      driveTo(g, { id: "go", text: () => `Go to ${where(g, meet.x, meet.z)} to meet ${info.who}`, x: meet.x, z: meet.z, radius: 25, onFootOk: true }),
      talkTo(g, {
        id: "talk-parent",
        text: `Talk to ${info.who}`,
        label: `Talk to ${info.who}`,
        who: () => ({ x: parent!.x, z: parent!.z }),
        talk: async () => {
          parent!.pose = "auto";
          await g.say(info.who.replace(/^(his|her) /, "").replace(/^\w/, (c) => c.toUpperCase()), `Officer, please help! ${info.name} wandered off in the park and I can't find them anywhere. ${info.clue}`, [
            { label: `Don't worry, I'll find ${info.name}!`, value: 0 },
          ]);
        },
      }),
      {
        id: "search",
        objective: () => `Search the park on foot and find ${info.name}`,
        enter: () => {
          s.marker({ x: area.x, z: area.z, color: "#2f6bff", radius: 32, area: true });
          g.toast("🔍 The blue circle on your map shows where to look.", "info", 4000);
        },
        update: () => {
          const l = lost!;
          if (dist(l.x, l.z, g.player.x, g.player.z) < 14) {
            l.pose = "wave";
            return "done";
          }
        },
      },
      talkTo(g, {
        id: "found",
        text: `You found ${info.name}! Go and say hello`,
        label: `Talk to ${info.name}`,
        who: () => ({ x: lost!.x, z: lost!.z }),
        talk: async () => {
          await g.say(info.name, info.kind === "child" ? "I got lost… I was looking at the ducks and then I couldn't see anyone! 😢" : "Oh my, these paths all look the same. I got a little lost.", [
            { label: "It's okay! Let's go back together. 🤝", value: 0 },
          ]);
          lost!.pose = "auto";
          following = true;
        },
      }),
      {
        id: "return",
        objective: () => `Bring ${info.name} back to ${info.who} – walk together or give them a ride`,
        enter: () => {
          s.marker({ x: parent!.x, z: parent!.z, color: "#3ddc84", icon: "♥", radius: 2 });
        },
        update: (_c, dt) => {
          const l = lost!;
          const v = g.player.vehicle;
          if (riding) {
            if (v) {
              l.x = v.x;
              l.z = v.z;
            } else {
              // Hop out next to the player.
              riding = false;
              l.setVisible(true);
              l.x = g.player.x + 1.2;
              l.z = g.player.z + 0.6;
            }
          } else if (following) {
            const d = dist(l.x, l.z, g.player.x, g.player.z);
            if (v && d < 6 && Math.abs(v.body.speed) < 2) {
              riding = true;
              l.speed = 0;
              l.setVisible(false);
              g.toast(`🚓 ${info.name} hops into your car.`, "info", 2500);
            } else if (d > 2.2) {
              const sp = Math.min(6.5, d * 1.4);
              const h = headingTo(l.x, l.z, g.player.x, g.player.z);
              l.heading = dampAngle(l.heading, h, 8, dt);
              l.x += Math.sin(h) * sp * dt;
              l.z += Math.cos(h) * sp * dt;
              l.speed = sp;
            } else l.speed = 0;
          }
          if (dist(l.x, l.z, parent!.x, parent!.z) < (riding ? 10 : 5)) {
            if (riding) {
              riding = false;
              l.setVisible(true);
              l.x = parent!.x + 1.2;
              l.z = parent!.z + 0.8;
            }
            return "done";
          }
        },
        exit: () => {
          following = false;
          if (riding) {
            riding = false;
            lost?.setVisible(true);
          }
        },
      },
      {
        id: "reunion",
        objective: "",
        enter: () => {
          lost!.speed = 0;
          parent!.pose = "wave";
          void g.say(info.who.replace(/^(his|her) /, "").replace(/^\w/, (c) => c.toUpperCase()), `${info.name}! I'm so happy you're safe! Thank you so much, officer! 💙`, [{ label: "Happy to help! 😊", value: 0 }]);
        },
        update: () => "done",
      },
    ],
    cleanup: () => s.run(),
  };
}
