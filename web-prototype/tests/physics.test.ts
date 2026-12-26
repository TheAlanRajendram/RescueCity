import { describe, expect, it } from "vitest";
import { CarBody, resolveCarPair } from "../src/physics/carBody";
import { CollisionWorld, circleVsBox } from "../src/physics/collision";
import { VEHICLE_SPECS } from "../src/entities/vehicleTypes";

const drive = (car: CarBody, seconds: number, c: Partial<{ throttle: number; brake: number; steer: number; handbrake: boolean }>) => {
  for (let t = 0; t < seconds; t += 1 / 60) car.step(1 / 60, { throttle: 0, brake: 0, steer: 0, handbrake: false, ...c });
};

describe("arcade car", () => {
  it("accelerates forward along its heading and respects top speed", () => {
    const car = new CarBody(VEHICLE_SPECS.sedan, 0, 0, 0);
    drive(car, 20, { throttle: 1 });
    expect(car.z).toBeGreaterThan(100);
    expect(Math.abs(car.x)).toBeLessThan(0.01);
    expect(car.speed).toBeLessThanOrEqual(VEHICLE_SPECS.sedan.maxSpeed + 0.01);
  });

  it("steers right with positive steer input", () => {
    const car = new CarBody(VEHICLE_SPECS.sedan, 0, 0, 0);
    drive(car, 3, { throttle: 1, steer: 1 });
    expect(car.heading).toBeGreaterThan(0.3);
    expect(car.x).toBeGreaterThan(0);
  });

  it("brakes to a stop then reverses", () => {
    const car = new CarBody(VEHICLE_SPECS.sedan, 0, 0, 0);
    drive(car, 3, { throttle: 1 });
    drive(car, 4, { brake: 1 });
    expect(car.speed).toBeLessThan(0);
  });

  it("flat tyres reduce top speed", () => {
    const healthy = new CarBody(VEHICLE_SPECS.sedan, 0, 0, 0);
    const flat = new CarBody(VEHICLE_SPECS.sedan, 0, 0, 0);
    flat.tireHealth = 0;
    drive(healthy, 20, { throttle: 1 });
    drive(flat, 20, { throttle: 1 });
    expect(flat.speed).toBeLessThan(healthy.speed * 0.6);
  });

  it("cannot drive through a wall and registers an impact", () => {
    const world = new CollisionWorld([{ minX: -10, maxX: 10, minZ: 20, maxZ: 30, height: 10 }], []);
    const car = new CarBody(VEHICLE_SPECS.sedan, 0, 0, 0);
    let maxImpact = 0;
    for (let t = 0; t < 6; t += 1 / 60) {
      car.step(1 / 60, { throttle: 1, brake: 0, steer: 0, handbrake: false });
      car.resolveStatic(world);
      maxImpact = Math.max(maxImpact, car.impact);
    }
    expect(car.z + car.spec.length / 2).toBeLessThanOrEqual(20.05);
    expect(maxImpact).toBeGreaterThan(5);
  });

  it("pushes two overlapping cars apart and exchanges momentum", () => {
    const a = new CarBody(VEHICLE_SPECS.sedan, 0, 0, 0);
    const b = new CarBody(VEHICLE_SPECS.sedan, 0, 4, 0);
    a.vz = 10;
    const impact = resolveCarPair(a, b);
    expect(impact).toBeGreaterThan(0);
    expect(b.vz).toBeGreaterThan(0);
    expect(a.vz).toBeLessThan(10);
    expect(b.z - a.z).toBeGreaterThan(4);
  });

  it("circleVsBox pushes out of the nearest face when inside", () => {
    const c = circleVsBox(9, 0, 1, { minX: -10, maxX: 10, minZ: -10, maxZ: 10, height: 5 });
    expect(c).toEqual({ nx: 1, nz: 0, depth: 2 });
  });

  it("segmentBlocked finds the first hit fraction", () => {
    const world = new CollisionWorld([{ minX: 5, maxX: 6, minZ: -1, maxZ: 1, height: 5 }], []);
    expect(world.segmentBlocked(0, 0, 10, 0, 1)).toBeCloseTo(0.5);
    expect(world.segmentBlocked(0, 0, 10, 0, 6)).toBe(1);
  });
});
