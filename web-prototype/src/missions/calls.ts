import type { Game } from "../game";
import type { CallGenerator } from "../gameplay/dispatch";
import type { Role } from "../core/types";
import { pursuitMission, patrolMission, lostMission } from "./police";
import { fireMission, pickFireBuilding, rescueMission, buildingFront } from "./fire";
import { medicMission } from "./medic";
import { where } from "./common";

const seed = (g: Game) => g.rng.int(1, 1_000_000);

export const CALL_GENERATORS: Record<Role, CallGenerator[]> = {
  police: [
    (g) => {
      const s = seed(g);
      return { role: "police", title: "🚗 Speeding car!", body: "A driver is racing through the streets. Catch them before someone gets hurt!", factory: () => pursuitMission(g, s) };
    },
    (g) => {
      const s = seed(g);
      return { role: "police", title: "📡 Speed patrol", body: "Neighbours say someone is driving too fast. Use your radar and pull them over.", factory: () => patrolMission(g, s) };
    },
    (g) => {
      const s = seed(g);
      return { role: "police", title: "🔍 Lost in the park", body: "Someone got lost in a park and their family needs help finding them.", factory: () => lostMission(g, s) };
    },
  ],
  fire: [
    (g, rng) => {
      const s = seed(g);
      const b = pickFireBuilding(g, rng);
      const f = buildingFront(g, b);
      return { role: "fire", title: "🔥 Building fire!", body: `Smoke is coming out of a building at ${where(g, f.x, f.z)}.`, factory: () => fireMission(g, s, b) };
    },
    (g) => {
      const s = seed(g);
      return { role: "fire", title: "🐱 Cat up a tree", body: "A kitten climbed too high and can't get down!", factory: () => rescueMission(g, s, "cat") };
    },
    (g) => {
      const s = seed(g);
      return { role: "fire", title: "🆘 Balcony rescue", body: "People are stuck on a balcony – bring the ladder!", factory: () => rescueMission(g, s, "people") };
    },
  ],
  medic: [
    (g) => {
      const s = seed(g);
      return { role: "medic", title: "🚑 Someone needs help", body: "A person got hurt and needs a ride to the hospital.", factory: () => medicMission(g, s) };
    },
  ],
};
