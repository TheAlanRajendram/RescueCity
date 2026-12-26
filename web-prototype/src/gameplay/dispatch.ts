import type { Game } from "../game";
import type { Role } from "../core/types";
import type { MissionFactory } from "./missionManager";
import { Rng } from "../core/rng";

export interface DispatchCall {
  title: string;
  body: string;
  role: Role;
  factory: MissionFactory;
}

export type CallGenerator = (g: Game, rng: Rng) => DispatchCall | null;

/** Generates random emergency calls while the player free-roams. */
export class Dispatch {
  private rng = new Rng(Date.now() % 100000);
  private cooldown = 18;
  pending: (DispatchCall & { timeLeft: number; total: number }) | null = null;
  enabled = true;

  constructor(
    private g: Game,
    private generators: Record<Role, CallGenerator[]>,
  ) {}

  reset(cooldown = 18) {
    this.pending = null;
    this.cooldown = cooldown;
  }

  update(dt: number) {
    const g = this.g;
    // No new calls during a mission or while "retry" is still offered after a failed one.
    if (!this.enabled || g.missions.active || g.missions.retryAvailable) {
      if (this.pending) {
        this.pending = null;
        g.hud.dispatch(null);
      }
      return;
    }
    if (this.pending) {
      this.pending.timeLeft -= dt;
      g.hud.dispatch(this.pending);
      if (g.input.pressed("accept")) {
        const call = this.pending;
        this.pending = null;
        g.hud.dispatch(null);
        g.missions.start(call.factory);
        this.cooldown = 25;
        return;
      }
      if (g.input.pressed("decline") || this.pending.timeLeft <= 0) {
        this.pending = null;
        g.hud.dispatch(null);
        this.cooldown = this.rng.range(20, 35);
      }
      return;
    }
    this.cooldown -= dt;
    if (this.cooldown > 0) return;
    // Prefer calls for the player's current service.
    const role: Role = this.rng.chance(0.6) ? g.player.role : this.rng.pick(["police", "fire", "medic"] as const);
    const gen = this.rng.pick(this.generators[role]);
    const call = gen(g, this.rng);
    if (!call) {
      this.cooldown = 5;
      return;
    }
    this.pending = { ...call, timeLeft: 20, total: 20 };
    g.audio.play("radio");
    g.events.emit("radio", { text: call.title });
  }
}
