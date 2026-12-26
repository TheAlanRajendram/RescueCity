import { describe, expect, it } from "vitest";
import { generateCity, isOnRoad, ROAD_W, LANE_OFFSET } from "../src/world/cityGen";
import {
  BUS_STOP_LANE, CURB_LANE, blockCrossings, busStops, loopLength, loopParam, loopPos, obstacleAlongPath, parkingSlots,
  passedParam, pedWalkTime, stoppingSpeed, weightedIndex,
} from "../src/ai/ambientLogic";
import { SignalCycle } from "../src/ai/traffic";

const city = generateCity(2026);

describe("walk signals", () => {
  it("only lets people start crossing while that road stays red long enough", () => {
    const sig = new SignalCycle();
    for (const axis of ["ns", "ew"] as const) {
      let allowed = 0;
      for (let t = 0; t < SignalCycle.CYCLE; t += 0.25) {
        const walk = pedWalkTime(t, axis);
        if (walk <= 0) continue;
        allowed++;
        // Traffic on the crossed road must stay red for the whole remaining walk time.
        for (let k = 0; k < walk - 0.01; k += 0.25) {
          sig.t = (t + k) % SignalCycle.CYCLE;
          expect(sig.state(axis)).toBe("red");
        }
      }
      expect(allowed).toBeGreaterThan(20);
    }
  });
});

describe("sidewalk loops and crossings", () => {
  const b = city.blocks[5 * 12 + 4];

  it("round-trips loop positions", () => {
    for (const inset of [1, 1.7, 2.2]) {
      const per = loopLength(b, inset);
      for (let t = 0.5; t < per; t += per / 13) {
        const p = loopPos(b, inset, t);
        expect(loopParam(b, inset, p.x, p.z)).toBeCloseTo(t, 5);
      }
    }
  });

  it("detects passing a loop parameter, including across the wrap", () => {
    expect(passedParam(9, 11, 10, 100)).toBe(true);
    expect(passedParam(11, 9, 10, 100)).toBe(true);
    expect(passedParam(98, 103, 1, 100)).toBe(true);
    expect(passedParam(12, 15, 10, 100)).toBe(false);
  });

  it("puts zebra crossings across the road between neighbouring blocks", () => {
    const cs = blockCrossings(city, b);
    expect(cs).toHaveLength(8);
    for (const c of cs) {
      const len = Math.hypot(c.bx - c.ax, c.bz - c.az);
      expect(len).toBeCloseTo(ROAD_W + 0.9, 5);
      const mid = { x: (c.ax + c.bx) / 2, z: (c.az + c.bz) / 2 };
      expect(isOnRoad(mid.x, mid.z)).toBe(true);
      expect(isOnRoad(c.ax, c.az)).toBe(false);
      expect(isOnRoad(c.bx, c.bz)).toBe(false);
      // Crossing the E-W road means walking along z.
      expect(c.axis === "ew" ? Math.abs(c.bz - c.az) : Math.abs(c.bx - c.ax)).toBeCloseTo(len, 5);
    }
    // Corner blocks of the city have fewer neighbours.
    expect(blockCrossings(city, city.blocks[0])).toHaveLength(4);
  });
});

describe("curb parking and bus stops", () => {
  const stops = busStops(city);
  const slots = parkingSlots(city, stops);
  const nearestRoadOffset = (x: number, z: number) => {
    const cx = Math.round((x + 744) / 124) * 124 - 744;
    const cz = Math.round((z + 744) / 124) * 124 - 744;
    return Math.min(Math.abs(x - cx), Math.abs(z - cz));
  };

  it("parks cars at the curb, clear of junctions, stations and bus stops", () => {
    expect(slots.length).toBeGreaterThan(300);
    for (const s of slots) {
      expect(isOnRoad(s.x, s.z)).toBe(true);
      expect(nearestRoadOffset(s.x, s.z)).toBeCloseTo(CURB_LANE, 5);
      expect(city.blocks[s.block].special).toBeUndefined();
      for (const n of city.nodes) expect(Math.hypot(n.x - s.x, n.z - s.z)).toBeGreaterThan(20);
      for (const st of stops) expect(Math.hypot(st.x - s.x, st.z - s.z)).toBeGreaterThanOrEqual(15);
    }
    // A parked car does not intrude into the driving lane.
    expect(CURB_LANE - 1.05 - (LANE_OFFSET + 1.05)).toBeGreaterThan(0);
  });

  it("faces parked cars and bus stops with right-hand traffic", () => {
    for (const s of [...slots.slice(0, 50), ...stops]) {
      // Right vector of the heading points away from the road centre, towards the curb.
      const rx = Math.cos(s.heading);
      const rz = -Math.sin(s.heading);
      const cx = Math.round((s.x + 744) / 124) * 124 - 744;
      const cz = Math.round((s.z + 744) / 124) * 124 - 744;
      const away = Math.abs(s.x - cx) < Math.abs(s.z - cz) ? { x: Math.sign(s.x - cx), z: 0 } : { x: 0, z: Math.sign(s.z - cz) };
      expect(rx * away.x + rz * away.z).toBeCloseTo(1, 5);
    }
  });

  it("links bus stops to the lane they sit on", () => {
    expect(stops.length).toBeGreaterThan(10);
    for (const s of stops) {
      const a = city.nodes[s.from];
      const b = city.nodes[s.to];
      expect(a.neighbors).toContain(b.id);
      const dx = (b.x - a.x) / 124;
      const dz = (b.z - a.z) / 124;
      expect(dx * Math.sin(s.heading) + dz * Math.cos(s.heading)).toBeCloseTo(1, 5);
      // The stop lies between the two nodes, BUS_STOP_LANE to the right of the centre line.
      const along = (s.x - a.x) * dx + (s.z - a.z) * dz;
      expect(along).toBeGreaterThan(20);
      expect(along).toBeLessThan(104);
      expect((s.x - a.x) * dz - (s.z - a.z) * dx).toBeCloseTo(BUS_STOP_LANE, 5);
      expect(isOnRoad(s.wx, s.wz)).toBe(false);
    }
  });
});

describe("path clearance", () => {
  const path = [{ x: 0, z: 0 }, { x: 0, z: 20 }, { x: 10, z: 30 }];

  it("finds people ahead on the path and ignores those beside or behind", () => {
    expect(obstacleAlongPath(path, 0, 0, 2, 40, [{ x: 0.5, z: 12 }], 2)).toBeCloseTo(10, 5);
    expect(obstacleAlongPath(path, 0, 0, 2, 40, [{ x: 4, z: 12 }], 2)).toBe(Infinity);
    expect(obstacleAlongPath(path, 0, 0, 10, 40, [{ x: 0, z: 4 }], 2)).toBe(Infinity);
    expect(obstacleAlongPath(path, 0, 0, 2, 40, [{ x: 5, z: 25 }], 2)).toBeCloseTo(18 + Math.hypot(5, 5), 5);
    expect(obstacleAlongPath(path, 0, 0, 2, 8, [{ x: 0, z: 15 }], 2)).toBe(Infinity);
  });

  it("computes a stopping speed that reaches zero at the margin", () => {
    expect(stoppingSpeed(3, 4)).toBe(0);
    expect(stoppingSpeed(12, 4, 4)).toBeCloseTo(8, 5);
  });

  it("picks weighted indices", () => {
    expect(weightedIndex([0, 0], 0.5)).toBe(-1);
    expect(weightedIndex([1, 0, 3], 0)).toBe(0);
    expect(weightedIndex([1, 0, 3], 0.3)).toBe(2);
    expect(weightedIndex([1, 0, 3], 0.999)).toBe(2);
  });
});
