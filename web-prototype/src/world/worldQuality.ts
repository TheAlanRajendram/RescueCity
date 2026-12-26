import type { Quality } from "../core/settings";

type Listener = (q: Quality) => void;

/** Shared world-graphics quality signal so world modules can react to quality changes without extra wiring. */
export const WorldQuality = {
  value: "medium" as Quality,
  listeners: [] as Listener[],
  set(q: Quality) {
    this.value = q;
    for (const l of this.listeners) l(q);
  },
  on(l: Listener) {
    this.listeners.push(l);
    l(this.value);
  },
};
