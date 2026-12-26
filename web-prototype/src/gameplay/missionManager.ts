import { MissionRunner, type MissionDef } from "./missionRunner";
import type { Game } from "../game";
import { ROLE_INFO } from "../core/types";

export type MissionFactory = () => MissionDef<Game>;

/** Runs one mission at a time, handles rewards, banners and retry. */
export class MissionManager {
  runner: MissionRunner<Game> | null = null;
  private factory: MissionFactory | null = null;
  retryAvailable: MissionFactory | null = null;
  private retryTimer = 0;
  /** Called after a successful mission (used for story progress). */
  onSuccess: ((def: MissionDef<Game>) => void) | null = null;

  constructor(private g: Game) {}

  get active() {
    return !!this.runner && this.runner.state === "running";
  }

  start(factory: MissionFactory) {
    this.abort();
    this.retryAvailable = null;
    this.factory = factory;
    const def = factory();
    this.runner = new MissionRunner(def, this.g);
    this.g.events.emit("missionStart", { title: def.title, role: def.role });
    this.g.hud.banner(def.title, `${ROLE_INFO[def.role].icon} ${def.story ? "Story mission" : "Emergency call"}`, false, 2600);
    this.g.audio.play("open");
  }

  abort() {
    if (this.runner && this.runner.state === "running") this.runner.abort();
    if (this.runner) this.g.missionHud = null;
    this.runner = null;
  }

  update(dt: number) {
    if (this.retryAvailable) {
      this.retryTimer -= dt;
      if (this.retryTimer <= 0) this.retryAvailable = null;
      else if (this.g.input.pressed("retry")) {
        this.start(this.retryAvailable);
        return;
      }
    }
    const r = this.runner;
    if (!r) return;
    r.update(dt);
    if (r.state !== "running") this.g.missionHud = null;
    if (r.state === "success") {
      const def = r.def;
      const bonuses = def.bonuses?.(this.g) ?? [];
      let total = def.xp;
      this.g.awardXp(def.role, def.xp, def.title);
      for (const b of bonuses) {
        if (b.xp > 0) {
          total += b.xp;
          this.g.awardXp(def.role, b.xp, b.reason);
        }
      }
      this.g.progress!.completed[def.id] = (this.g.progress!.completed[def.id] ?? 0) + 1;
      this.g.hud.banner("MISSION PASSED!", `+${total} XP${bonuses.length ? " • " + bonuses.filter((b) => b.xp > 0).map((b) => b.reason).join(" • ") : ""}`);
      this.g.effects.burstConfetti(this.g.player.x, 3, this.g.player.z);
      this.g.audio.play("success");
      this.g.events.emit("missionEnd", { title: def.title, success: true });
      this.runner = null;
      this.onSuccess?.(def);
      void this.g.autosave();
    } else if (r.state === "failed") {
      const def = r.def;
      this.g.hud.banner("MISSION FAILED", `${r.failReason} • Press ${this.g.hud.key("retry")} to try again`, true, 5000);
      this.g.audio.play("fail");
      this.g.events.emit("missionEnd", { title: def.title, success: false, reason: r.failReason });
      this.retryAvailable = this.factory;
      this.retryTimer = 12;
      this.runner = null;
    }
  }

  /** HUD objective info. */
  get objective() {
    const r = this.runner;
    if (!r || r.state !== "running") return null;
    return { title: r.def.title, text: r.objective, timer: r.timeLeft };
  }
}
