import { CELL, GRID, HALF, nodeId, type RoadNode } from "../world/cityGen";
import type { Vec2 } from "../core/math";

/** Nearest intersection node to a world position. */
export function nearestNode(nodes: RoadNode[], x: number, z: number): RoadNode {
  const i = Math.max(0, Math.min(GRID, Math.round((x + HALF) / CELL)));
  const j = Math.max(0, Math.min(GRID, Math.round((z + HALF) / CELL)));
  return nodes[nodeId(i, j)];
}

/** A* over the intersection graph. Returns node ids from start to goal (inclusive). */
export function findPath(nodes: RoadNode[], start: number, goal: number): number[] {
  if (start === goal) return [start];
  const g = new Map<number, number>([[start, 0]]);
  const came = new Map<number, number>();
  const open = new Set<number>([start]);
  const h = (id: number) => Math.abs(nodes[id].x - nodes[goal].x) + Math.abs(nodes[id].z - nodes[goal].z);
  const f = new Map<number, number>([[start, h(start)]]);

  while (open.size) {
    let current = -1;
    let best = Infinity;
    for (const id of open) {
      const v = f.get(id)!;
      if (v < best) {
        best = v;
        current = id;
      }
    }
    if (current === goal) {
      const path = [current];
      while (came.has(current)) {
        current = came.get(current)!;
        path.unshift(current);
      }
      return path;
    }
    open.delete(current);
    for (const n of nodes[current].neighbors) {
      const cost = g.get(current)! + Math.abs(nodes[n].x - nodes[current].x) + Math.abs(nodes[n].z - nodes[current].z);
      if (cost < (g.get(n) ?? Infinity)) {
        came.set(n, current);
        g.set(n, cost);
        f.set(n, cost + h(n));
        open.add(n);
      }
    }
  }
  return [];
}

/** Snaps a position onto the nearest road centerline. */
export function snapToRoad(x: number, z: number): Vec2 {
  const ri = Math.round((x + HALF) / CELL);
  const rj = Math.round((z + HALF) / CELL);
  const rx = ri * CELL - HALF;
  const rz = rj * CELL - HALF;
  return Math.abs(x - rx) < Math.abs(z - rz) ? { x: rx, z } : { x, z: rz };
}

/** Polyline route following roads from one point to another, for GPS display. */
export function routeBetween(nodes: RoadNode[], from: Vec2, to: Vec2): Vec2[] {
  const a = snapToRoad(from.x, from.z);
  const b = snapToRoad(to.x, to.z);
  const na = nearestNode(nodes, a.x, a.z);
  const nb = nearestNode(nodes, b.x, b.z);
  const ids = findPath(nodes, na.id, nb.id);
  const pts: Vec2[] = [{ x: from.x, z: from.z }, a];
  for (const id of ids) pts.push({ x: nodes[id].x, z: nodes[id].z });
  pts.push(b, { x: to.x, z: to.z });
  return pts;
}
