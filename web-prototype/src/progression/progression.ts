import { ROLES, type Role } from "../core/types";

export interface Unlock {
  id: string;
  name: string;
  description: string;
  role?: Role;
  level?: number;
  rank?: number;
}

export const RANKS = [
  { xp: 0, title: "Cadet" },
  { xp: 300, title: "Rookie" },
  { xp: 900, title: "Officer" },
  { xp: 1800, title: "Senior Officer" },
  { xp: 3200, title: "City Hero" },
  { xp: 5200, title: "Rescue Legend" },
];

export const UNLOCKS: Unlock[] = [
  { id: "police_spikes", name: "Extra Spike Strips", description: "Carry 4 spike strips instead of 2.", role: "police", level: 2 },
  { id: "police_interceptor", name: "Interceptor Engine", description: "Your police car is faster.", role: "police", level: 3 },
  { id: "fire_tank", name: "Big Water Tank", description: "Your hose sprays stronger and further.", role: "fire", level: 2 },
  { id: "fire_engine", name: "Turbo Fire Engine", description: "Your fire truck is faster.", role: "fire", level: 3 },
  { id: "medic_suspension", name: "Comfy Suspension", description: "Bumps upset your patients half as much.", role: "medic", level: 2 },
  { id: "medic_engine", name: "Rapid Response Engine", description: "Your ambulance is faster.", role: "medic", level: 3 },
  { id: "livery_gold", name: "Golden Hero Livery", description: "Gold stripes on all your vehicles.", rank: 4 },
];

export interface ProgressData {
  version: 1;
  xp: Record<Role, number>;
  completed: Record<string, number>;
  story: number;
  unlocks: string[];
  playTime: number;
  lastRole: Role;
  timeOfDay: number;
}

export function newProgress(): ProgressData {
  return {
    version: 1,
    xp: { police: 0, fire: 0, medic: 0 },
    completed: {},
    story: 0,
    unlocks: [],
    playTime: 0,
    lastRole: "police",
    timeOfDay: 9.5,
  };
}

export const totalXp = (p: ProgressData) => ROLES.reduce((s, r) => s + p.xp[r], 0);

export function rankIndex(xp: number): number {
  let r = 0;
  for (let i = 0; i < RANKS.length; i++) if (xp >= RANKS[i].xp) r = i;
  return r;
}

/** Service level: level n needs 150 * n * (n - 1) XP (0, 300, 900, 1800, ...). */
export function roleLevel(xp: number): number {
  let n = 1;
  while (150 * (n + 1) * n <= xp) n++;
  return n;
}

export const xpForLevel = (n: number) => 150 * n * (n - 1);

export interface XpResult {
  rankUp?: { rank: number; title: string };
  levelUp?: { role: Role; level: number };
  unlocked: Unlock[];
}

export function addXp(p: ProgressData, role: Role, amount: number): XpResult {
  const prevRank = rankIndex(totalXp(p));
  const prevLevel = roleLevel(p.xp[role]);
  p.xp[role] += Math.max(0, Math.round(amount));
  const rank = rankIndex(totalXp(p));
  const level = roleLevel(p.xp[role]);
  const result: XpResult = { unlocked: [] };
  if (rank > prevRank) result.rankUp = { rank, title: RANKS[rank].title };
  if (level > prevLevel) result.levelUp = { role, level };
  result.unlocked = grantEarnedUnlocks(p);
  return result;
}

/** Adds every unlock the player has earned with their XP but doesn't own yet; returns the new ones. */
export function grantEarnedUnlocks(p: ProgressData): Unlock[] {
  const rank = rankIndex(totalXp(p));
  const added: Unlock[] = [];
  for (const u of UNLOCKS) {
    if (p.unlocks.includes(u.id)) continue;
    const ok =
      (u.role !== undefined && u.level !== undefined && roleLevel(p.xp[u.role]) >= u.level) ||
      (u.rank !== undefined && rank >= u.rank);
    if (ok) {
      p.unlocks.push(u.id);
      added.push(u);
    }
  }
  return added;
}

export const hasUnlock = (p: ProgressData, id: string) => p.unlocks.includes(id);

/** Fills in fields missing from older or partial saves. */
export function migrateProgress(raw: unknown): ProgressData {
  const base = newProgress();
  if (!raw || typeof raw !== "object") return base;
  const r = raw as Partial<ProgressData>;
  const p: ProgressData = {
    ...base,
    ...r,
    version: 1,
    xp: { ...base.xp, ...(r.xp ?? {}) },
    completed: { ...(r.completed ?? {}) },
    story: typeof r.story === "number" && Number.isFinite(r.story) ? Math.max(0, Math.floor(r.story)) : 0,
    unlocks: Array.isArray(r.unlocks) ? [...r.unlocks] : [],
  };
  grantEarnedUnlocks(p);
  return p;
}
