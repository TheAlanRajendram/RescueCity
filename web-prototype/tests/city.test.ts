import { describe, expect, it } from "vitest";
import { generateCity, isOnRoad, blockAt, roadPos, GRID, describeLocation, ROAD_W } from "../src/world/cityGen";
import { findPath, nearestNode, routeBetween } from "../src/ai/roadGraph";

describe("city generator", () => {
  const city = generateCity(42);

  it("is deterministic for a seed", () => {
    const again = generateCity(42);
    expect(again.buildings.length).toBe(city.buildings.length);
    expect(again.buildings[10]).toEqual(city.buildings[10]);
    expect(generateCity(7).buildings[10]).not.toEqual(city.buildings[10]);
  });

  it("creates one station per service with a building", () => {
    const roles = city.stations.map((s) => s.role).sort();
    expect(roles).toEqual(["fire", "medic", "police"]);
    for (const s of city.stations) expect(city.buildings[s.building]).toBeDefined();
  });

  it("never places buildings on roads", () => {
    for (const b of city.buildings) {
      for (const [x, z] of [
        [b.x - b.w / 2, b.z - b.d / 2],
        [b.x + b.w / 2, b.z + b.d / 2],
        [b.x - b.w / 2, b.z + b.d / 2],
        [b.x + b.w / 2, b.z - b.d / 2],
      ]) {
        expect(isOnRoad(x, z), `building ${b.id} corner on road`).toBe(false);
        expect(blockAt(city, x, z)?.index).toBe(b.block);
      }
    }
  });

  it("detects road surfaces", () => {
    expect(isOnRoad(roadPos(3), roadPos(3) + 50)).toBe(true);
    expect(isOnRoad(roadPos(3) + ROAD_W, roadPos(3) + 50)).toBe(false);
  });

  it("builds a fully connected road graph", () => {
    expect(city.nodes.length).toBe((GRID + 1) ** 2);
    const path = findPath(city.nodes, 0, city.nodes.length - 1);
    expect(path[0]).toBe(0);
    expect(path[path.length - 1]).toBe(city.nodes.length - 1);
    // Manhattan grid: shortest path visits exactly 2*GRID + 1 nodes.
    expect(path.length).toBe(GRID * 2 + 1);
  });

  it("routes between arbitrary points along roads", () => {
    const route = routeBetween(city.nodes, { x: -300, z: -300 }, { x: 250, z: 410 });
    expect(route.length).toBeGreaterThan(3);
    expect(route[0]).toEqual({ x: -300, z: -300 });
    expect(nearestNode(city.nodes, roadPos(2) + 3, roadPos(4) - 3).id).toBe(4 * (GRID + 1) + 2);
  });

  it("describes locations with street names", () => {
    expect(describeLocation(city, roadPos(1), roadPos(2))).toBe("Oak Street & 2nd Avenue");
  });
});
