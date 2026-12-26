export type Role = "police" | "fire" | "medic";

export const ROLES: readonly Role[] = ["police", "fire", "medic"];

export const ROLE_INFO: Record<Role, { name: string; title: string; color: string; icon: string }> = {
  police: { name: "Police", title: "Police Officer", color: "#2f6bff", icon: "🚓" },
  fire: { name: "Fire", title: "Firefighter", color: "#ff4b2b", icon: "🚒" },
  medic: { name: "Ambulance", title: "Paramedic", color: "#18c37e", icon: "🚑" },
};

export type ToastKind = "info" | "good" | "warn";

/** Events shared between gameplay, UI and audio. */
export interface GameEvents {
  toast: { text: string; kind?: ToastKind };
  xp: { role: Role; amount: number; reason: string };
  rankUp: { rank: number; title: string };
  unlock: { id: string; name: string };
  impact: { x: number; z: number; strength: number; byPlayer: boolean };
  missionStart: { title: string; role: Role };
  missionEnd: { title: string; success: boolean; reason?: string };
  radio: { text: string };
  ui: { sound: "click" | "open" | "close" | "success" | "fail" | "radio" | "ticket" };
}
