export interface Interactable {
  x: number;
  z: number;
  radius: number;
  label: string;
  /** Whether it can be used from inside a vehicle (default: on foot only). */
  inVehicle?: boolean;
  enabled?: () => boolean;
  onUse: () => void;
  /** Higher wins when several are in range. */
  priority?: number;
  /** Dynamic position (e.g. a moving vehicle). */
  follow?: () => { x: number; z: number };
}

/** Registry of "Press E to ..." interactions. */
export class InteractionSystem {
  private items = new Set<Interactable>();

  add(i: Interactable): () => void {
    this.items.add(i);
    return () => this.items.delete(i);
  }

  remove(i: Interactable) {
    this.items.delete(i);
  }

  clear() {
    this.items.clear();
  }

  find(x: number, z: number, inVehicle: boolean): Interactable | null {
    let best: Interactable | null = null;
    let bestScore = Infinity;
    for (const i of this.items) {
      if (!!i.inVehicle !== inVehicle) continue;
      if (i.enabled && !i.enabled()) continue;
      const p = i.follow ? i.follow() : i;
      const d = Math.hypot(p.x - x, p.z - z);
      if (d > i.radius) continue;
      const score = d - (i.priority ?? 0) * 100;
      if (score < bestScore) {
        bestScore = score;
        best = i;
      }
    }
    return best;
  }
}
