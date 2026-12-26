import type { Game } from "../game";
import type { MissionDef } from "../gameplay/missionRunner";
import type { Role } from "../core/types";
import { Rng } from "../core/rng";
import { Scope, instant } from "./common";
import { patrolMission, pursuitSteps } from "./police";
import { rescueMission, fireSteps, pickFireBuilding } from "./fire";
import { medicMission, medicSteps } from "./medic";

export interface StoryMission {
  id: string;
  title: string;
  role: Role;
  description: string;
  create(g: Game): MissionDef<Game>;
}

function stormDay(g: Game): MissionDef<Game> {
  const s = new Scope(g);
  const rng = new Rng(Date.now() % 9999);
  const fireStats = { time: 0, neighbourHit: false };
  const medicStats = { comfort: 100 };
  const chaseStats = { bumps: 0, spikesHit: false };
  const building = pickFireBuilding(g, rng, 180, 600);
  return {
    id: "story-4",
    title: "Storm Day",
    role: "police",
    xp: 600,
    story: true,
    steps: [
      instant("storm-start", () => {
        g.env.targetRain = 1;
        s.add(() => (g.env.targetRain = 0));
        void g.say("Chief Rivera", "A big storm is hitting Rescue City! Lightning has started a fire, people need help and someone is driving dangerously in the rain. The whole city needs you, hero! ⛈️", [
          { label: "I'm ready! 💪", value: 0 },
        ]);
      }),
      ...fireSteps(g, s, building, fireStats),
      instant("storm-2", () => {
        g.toast("📻 Great work! Next: someone slipped in the rain and needs an ambulance!", "good", 5000);
      }),
      ...medicSteps(g, s, rng, medicStats, true),
      instant("storm-3", () => {
        g.toast("📻 Last call: a car is speeding dangerously in the storm. Get your police car!", "warn", 5000);
      }),
      ...pursuitSteps(g, s, rng, chaseStats),
      instant("storm-end", () => {
        g.env.targetRain = 0;
        void g.say("Chief Rivera", "The storm is over and everyone is safe thanks to you! You are a true Rescue City Hero! 🏆🌈", [{ label: "Thank you, Chief! 😄", value: 0 }]);
      }),
    ],
    cleanup: () => s.run(),
    bonuses: () => [{ xp: Math.round((medicStats.comfort / 100) * 60), reason: "Smooth ride in the storm" }],
  };
}

export const STORY: StoryMission[] = [
  {
    id: "story-1",
    title: "First Day on the Job",
    role: "police",
    description: "Learn to drive your police car and pull over a speeding driver.",
    create: (g) => patrolMission(g, 101, true),
  },
  {
    id: "story-2",
    title: "Here, Kitty Kitty!",
    role: "fire",
    description: "A cat is stuck in a tree. Use your fire truck's ladder!",
    create: (g) => rescueMission(g, 202, "cat", true),
  },
  {
    id: "story-3",
    title: "Helping Hands",
    role: "medic",
    description: "Pick up a patient and drive them gently to the hospital.",
    create: (g) => medicMission(g, 303, true),
  },
  {
    id: "story-4",
    title: "Storm Day",
    role: "police",
    description: "The grand finale: fire, rescue and a chase – all in a thunderstorm!",
    create: (g) => stormDay(g),
  },
];
