/** Small pure helpers shared by missions (kept separate so they can be unit tested). */

/**
 * Kid-friendly countdown for driving somewhere: city roads are a grid, so the real route is up to ~1.4×
 * the straight-line distance; assume a relaxed average speed (12 m/s ≈ 43 km/h) plus generous slack.
 */
export function fairDriveTime(straightDistance: number, slack = 40): number {
  return Math.round((Math.max(0, straightDistance) * 1.4) / 12 + slack);
}

/** Signed distance of a point in front of a wall plane (positive = outside, on the street side). */
export function frontDepth(px: number, pz: number, front: { x: number; z: number; nx: number; nz: number }): number {
  return (px - front.x) * front.nx + (pz - front.z) * front.nz;
}

/** Distance from a point inside a rectangle to its nearest edge. */
export function edgeDistance(x: number, z: number, r: { x0: number; z0: number; x1: number; z1: number }): number {
  return Math.min(x - r.x0, r.x1 - x, z - r.z0, r.z1 - z);
}
