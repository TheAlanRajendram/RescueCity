import type { Game } from "../game";
import type { MissionDef, MissionStep } from "../gameplay/missionRunner";
import type { Character } from "../entities/character";
import { randomLook } from "../entities/character";
import { Rng } from "../core/rng";
import { dist, headingTo } from "../core/math";
import { hasUnlock } from "../progression/progression";
import { stationFor } from "../world/cityGen";
import { fairDriveTime } from "../gameplay/missionRules";
import { Scope, driveTo, getInVehicle, pickSidewalkSpot, talkTo, where } from "./common";

const PATIENTS = [
  { says: "Ouch! I twisted my ankle playing football. ⚽", reply: "Don't worry, we'll get you to the hospital to check it!" },
  { says: "I feel dizzy… I think I forgot to drink water in the sun. ☀️", reply: "Let's get you somewhere cool. Here's some water!" },
  { says: "I fell off my scooter and hurt my wrist. 🛴", reply: "Brave kid! We'll have a doctor look at it." },
  { says: "My tummy hurts a lot… 🤢", reply: "We'll take you to the doctor right away." },
  { says: "I slipped on a wet step and bumped my knee. 🌧️", reply: "Let's put a nice bandage on it and see the doctor." },
];

export function medicSteps(g: Game, s: Scope, rng: Rng, stats: { comfort: number }, relaxed: boolean): MissionStep<Game>[] {
  const spot = pickSidewalkSpot(g, rng, 260, 650, (b) => !b.special);
  const info = rng.pick(PATIENTS);
  const hospital = stationFor(g.city, "medic");
  const drop = { x: hospital.entrance.x, z: hospital.entrance.z - 9 };
  let patient: Character | null = null;
  let friend: Character | null = null;
  const softer = () => (g.progress && hasUnlock(g.progress, "medic_suspension") ? 0.5 : 1);

  return [
    {
      id: "medic-setup",
      objective: "",
      enter: () => {
        patient = s.npc(g.spawnNpc(randomLook(rng, rng.chance(0.5)), spot.x, spot.z, spot.facing, "sit"));
        friend = s.npc(g.spawnNpc(randomLook(rng), spot.x + spot.nz * 1.5, spot.z - spot.nx * 1.5, spot.facing, "wave"));
        s.add(() => {
          g.onPlayerImpact = null;
          g.missionHud = null;
        });
      },
      update: () => "done",
    },
    getInVehicle(g, "medic"),
    driveTo(g, {
      id: "drive-patient",
      text: () => `Hurry to the patient at ${where(g, spot.x, spot.z)}! 🚨`,
      x: spot.x + spot.nx * 6,
      z: spot.z + spot.nz * 6,
      radius: 18,
      color: "#18c37e",
      icon: "✚",
      role: "medic",
      timer: relaxed ? undefined : () => fairDriveTime(dist(g.player.x, g.player.z, spot.x, spot.z)),
    }),
    talkTo(g, {
      id: "help",
      text: "Get out and help the patient",
      label: "Help the patient",
      color: "#18c37e",
      who: () => ({ x: patient!.x, z: patient!.z }),
      talk: async () => {
        patient!.heading = headingTo(patient!.x, patient!.z, g.player.x, g.player.z);
        await g.say("Patient", info.says, [{ label: info.reply, value: 0 }]);
        await g.say("Patient", "Thank you! I feel better already knowing you're here. 😊", [{ label: "Let's get you into the ambulance.", value: 0 }]);
        patient!.setVisible(false);
        friend!.pose = "auto";
        g.toast("🛏️ The patient is safely on the stretcher in the ambulance.", "good");
      },
    }),
    getInVehicle(g, "medic"),
    {
      id: "to-hospital",
      objective: "Drive carefully to the City Hospital 🏥 – bumps make your patient uncomfortable!",
      enter: (_c, r) => {
        stats.comfort = 100;
        s.marker({ x: drop.x, z: drop.z, color: "#18c37e", icon: "H", radius: 5 });
        g.onPlayerImpact = (strength) => {
          stats.comfort = Math.max(0, stats.comfort - strength * 2.5 * softer());
          if (strength > 5) g.toast("😣 Ouch! Careful with the patient!", "warn", 1500);
        };
        if (!relaxed) r.startTimer(fairDriveTime(dist(g.player.x, g.player.z, drop.x, drop.z), 50));
      },
      update: (_c, dt) => {
        const v = g.player.vehicle;
        if (v && v.role === "medic") {
          const lat = Math.abs(v.body.accelLat);
          if (lat > 8) stats.comfort = Math.max(0, stats.comfort - (lat - 8) * dt * 2 * softer());
        }
        const col = stats.comfort > 66 ? "#3ddc84" : stats.comfort > 33 ? "#ffb020" : "#ff4b2b";
        g.missionHud = { text: `🙂 Patient comfort: ${Math.round(stats.comfort)}%`, meter: { value: stats.comfort / 100, color: col } };
        if (v?.role === "medic" && dist(v.x, v.z, drop.x, drop.z) < 12 && Math.abs(v.body.speed) < 2) return "done";
      },
      exit: (_c, r) => {
        r.stopTimer();
        g.onPlayerImpact = null;
      },
    },
    {
      id: "handover",
      objective: "",
      enter: () => {
        void g.say("Nurse", "Thank you! We'll take great care of your patient from here. Great driving! 👩‍⚕️", [{ label: "Glad to help! 🚑", value: 0 }]);
      },
      update: () => "done",
    },
  ];
}

export function medicMission(g: Game, seed: number, story = false): MissionDef<Game> {
  const s = new Scope(g);
  const rng = new Rng(seed);
  const stats = { comfort: 100 };
  return {
    id: story ? "story-3" : "medic-transport",
    title: story ? "Helping Hands" : "Patient Transport",
    role: "medic",
    xp: story ? 220 : 160,
    story,
    steps: medicSteps(g, s, rng, stats, story),
    cleanup: () => s.run(),
    bonuses: () => [{ xp: Math.round((stats.comfort / 100) * 80), reason: `Smooth ride (${Math.round(stats.comfort)}% comfort)` }],
  };
}
