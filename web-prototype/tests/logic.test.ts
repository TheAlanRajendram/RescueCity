import { describe, expect, it } from "vitest";
import { MissionRunner, type MissionDef } from "../src/gameplay/missionRunner";
import { addXp, newProgress, roleLevel, rankIndex, migrateProgress } from "../src/progression/progression";
import { FireSim } from "../src/gameplay/fireSim";
import { edgeDistance, fairDriveTime, frontDepth } from "../src/gameplay/missionRules";

interface Ctx {
  arrived: boolean;
  log: string[];
}

const def = (overrides: Partial<MissionDef<Ctx>> = {}): MissionDef<Ctx> => ({
  id: "test",
  title: "Test",
  role: "police",
  xp: 100,
  steps: [
    { id: "drive", objective: "Drive", update: (c) => (c.arrived ? "done" : undefined), exit: (c) => void c.log.push("exit-drive") },
    { id: "timed", objective: (c) => `Hurry ${c.log.length}`, enter: (_c, r) => r.startTimer(5), update: (_c, _dt, r) => (r.stepElapsed > 2 ? "done" : undefined) },
  ],
  cleanup: (c) => void c.log.push("cleanup"),
  ...overrides,
});

describe("mission runner", () => {
  it("advances through steps and cleans up once on success", () => {
    const ctx: Ctx = { arrived: false, log: [] };
    const r = new MissionRunner(def(), ctx);
    r.update(1);
    expect(r.objective).toBe("Drive");
    ctx.arrived = true;
    r.update(0.1);
    expect(r.step.id).toBe("timed");
    expect(r.objective).toBe("Hurry 1");
    for (let i = 0; i < 30; i++) r.update(0.1);
    expect(r.state).toBe("success");
    expect(ctx.log).toEqual(["exit-drive", "cleanup"]);
  });

  it("fails when the timer runs out", () => {
    const ctx: Ctx = { arrived: true, log: [] };
    const r = new MissionRunner(
      def({ steps: [{ id: "wait", objective: "Wait", enter: (_c, run) => run.startTimer(1) }] }),
      ctx,
    );
    r.update(0.6);
    expect(r.state).toBe("running");
    r.update(0.6);
    expect(r.state).toBe("failed");
    expect(r.failReason).toBe("Time ran out!");
    expect(ctx.log).toEqual(["cleanup"]);
  });

  it("supports goto and explicit failure results", () => {
    const ctx: Ctx = { arrived: false, log: [] };
    const r = new MissionRunner(
      def({
        steps: [
          { id: "a", objective: "A", update: () => ({ goto: "c" }) },
          { id: "b", objective: "B" },
          { id: "c", objective: "C", update: () => ({ fail: "Suspect got away" }) },
        ],
      }),
      ctx,
    );
    r.update(0.1);
    expect(r.step.id).toBe("c");
    r.update(0.1);
    expect(r.state).toBe("failed");
    expect(r.failReason).toBe("Suspect got away");
  });
});

describe("progression", () => {
  it("computes levels and ranks from XP", () => {
    expect(roleLevel(0)).toBe(1);
    expect(roleLevel(299)).toBe(1);
    expect(roleLevel(300)).toBe(2);
    expect(roleLevel(900)).toBe(3);
    expect(rankIndex(0)).toBe(0);
    expect(rankIndex(950)).toBe(2);
  });

  it("awards rank ups and unlocks exactly once", () => {
    const p = newProgress();
    const r1 = addXp(p, "police", 320);
    expect(r1.rankUp?.title).toBe("Rookie");
    expect(r1.levelUp).toEqual({ role: "police", level: 2 });
    expect(r1.unlocked.map((u) => u.id)).toEqual(["police_spikes"]);
    const r2 = addXp(p, "police", 10);
    expect(r2.unlocked).toEqual([]);
    expect(r2.rankUp).toBeUndefined();
  });

  it("migrates partial saves", () => {
    const p = migrateProgress({ xp: { fire: 50 }, story: 2 });
    expect(p.xp).toEqual({ police: 0, fire: 50, medic: 0 });
    expect(p.story).toBe(2);
    expect(p.unlocks).toEqual([]);
  });

  it("repairs broken story progress and restores unlocks already earned", () => {
    const p = migrateProgress({ xp: { fire: 320 }, story: -3 });
    expect(p.story).toBe(0);
    expect(p.unlocks).toEqual(["fire_tank"]);
    expect(migrateProgress({ story: "2" }).story).toBe(0);
  });
});

describe("fire simulation", () => {
  const building = { id: 0, x: 0, z: 0, w: 12, d: 12, h: 7, kind: "house" as const, variant: 0, color: 0, roof: "gable" as const, block: 0, flammable: true };

  it("grows and spreads when left alone", () => {
    const sim = new FireSim(1);
    sim.addBuilding(building);
    sim.igniteNear(0, 0, -6, 1);
    for (let i = 0; i < 600; i++) sim.update(0.1);
    expect(sim.litCount()).toBeGreaterThan(3);
  });

  it("is extinguished by spraying at it", () => {
    const sim = new FireSim(1);
    sim.addBuilding(building);
    sim.igniteNear(0, 0, -6, 2);
    for (let i = 0; i < 600 && !sim.isOut; i++) {
      sim.update(0.05);
      const hottest = sim.cells.reduce((a, b) => (b.intensity > a.intensity ? b : a));
      const dx = hottest.x;
      const dz = hottest.z + 16;
      const len = Math.hypot(dx, dz);
      sim.spray(0, 1.5, -16, dx / len, 0, dz / len, 25, 1.5, 0.05);
    }
    expect(sim.isOut).toBe(true);
  });
  it("can drop unreachable cells so a fire never hides behind a building", () => {
    const sim = new FireSim(1);
    sim.addBuilding({ ...building, d: 30 });
    const front = { x: 0, z: -15, nx: 0, nz: -1 };
    sim.keepCells((c) => frontDepth(c.x, c.z, front) > -14);
    expect(sim.cells.length).toBeGreaterThan(0);
    expect(sim.cells.every((c) => c.z < -15 + 14)).toBe(true);
    expect(sim.cells.some((c) => c.nz === 1)).toBe(false);
  });
});

describe("mission rules", () => {
  it("gives kids enough time to drive the grid route", () => {
    expect(fairDriveTime(0)).toBe(40);
    // 500 m straight line ≈ 700 m of streets; still doable at ~43 km/h.
    expect(fairDriveTime(500)).toBeGreaterThanOrEqual(Math.ceil((500 * 1.4) / 12));
    expect(fairDriveTime(-5)).toBe(40);
  });

  it("measures how far a point is from a block edge", () => {
    const blk = { x0: 0, z0: 0, x1: 100, z1: 100 };
    expect(edgeDistance(5, 50, blk)).toBe(5);
    expect(edgeDistance(50, 50, blk)).toBe(50);
    expect(edgeDistance(97, 98, blk)).toBe(2);
  });
});
