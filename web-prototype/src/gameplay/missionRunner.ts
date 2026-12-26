import type { Role } from "../core/types";

export type StepResult = void | "done" | { fail: string } | { goto: string };

export interface MissionStep<C> {
  id: string;
  objective: string | ((c: C) => string);
  enter?(c: C, r: MissionRunner<C>): void;
  update?(c: C, dt: number, r: MissionRunner<C>): StepResult;
  exit?(c: C, r: MissionRunner<C>): void;
}

export interface Bonus {
  xp: number;
  reason: string;
}

export interface MissionDef<C> {
  id: string;
  title: string;
  role: Role;
  xp: number;
  /** Story missions are not offered by dispatch. */
  story?: boolean;
  steps: MissionStep<C>[];
  /** Called once when the mission ends for any reason. */
  cleanup?(c: C): void;
  /** Extra XP computed at the end of a successful mission. */
  bonuses?(c: C): Bonus[];
}

export type MissionState = "running" | "success" | "failed";

/** Runs a mission as a simple step state machine with an optional countdown. */
export class MissionRunner<C> {
  state: MissionState = "running";
  failReason = "";
  stepIndex = 0;
  elapsed = 0;
  stepElapsed = 0;
  timeLeft: number | null = null;
  private cleaned = false;

  constructor(
    readonly def: MissionDef<C>,
    readonly ctx: C,
  ) {
    if (def.steps.length === 0) throw new Error(`Mission ${def.id} has no steps`);
    this.enterStep();
  }

  get step(): MissionStep<C> {
    return this.def.steps[this.stepIndex];
  }

  get objective(): string {
    if (this.state !== "running") return "";
    const o = this.step.objective;
    return typeof o === "function" ? o(this.ctx) : o;
  }

  startTimer(seconds: number) {
    this.timeLeft = seconds;
  }

  stopTimer() {
    this.timeLeft = null;
  }

  update(dt: number) {
    if (this.state !== "running") return;
    this.elapsed += dt;
    this.stepElapsed += dt;
    if (this.timeLeft !== null) {
      this.timeLeft -= dt;
      if (this.timeLeft <= 0) {
        this.timeLeft = 0;
        this.fail("Time ran out!");
        return;
      }
    }
    const res = this.step.update?.(this.ctx, dt, this);
    if (this.state !== "running" || !res) return;
    if (res === "done") this.advance();
    else if ("fail" in res) this.fail(res.fail);
    else if ("goto" in res) this.goto(res.goto);
  }

  advance() {
    this.step.exit?.(this.ctx, this);
    this.stepIndex++;
    if (this.stepIndex >= this.def.steps.length) {
      this.state = "success";
      this.stepIndex = this.def.steps.length - 1;
      this.finish();
      return;
    }
    this.enterStep();
  }

  goto(id: string) {
    const idx = this.def.steps.findIndex((s) => s.id === id);
    if (idx < 0) throw new Error(`Unknown step ${id}`);
    this.step.exit?.(this.ctx, this);
    this.stepIndex = idx;
    this.enterStep();
  }

  fail(reason: string) {
    if (this.state !== "running") return;
    this.step.exit?.(this.ctx, this);
    this.state = "failed";
    this.failReason = reason;
    this.finish();
  }

  /** Stops the mission without success or failure bookkeeping. */
  abort() {
    if (this.state === "running") {
      this.step.exit?.(this.ctx, this);
      this.state = "failed";
      this.failReason = "Mission cancelled";
    }
    this.finish();
  }

  private enterStep() {
    this.stepElapsed = 0;
    this.step.enter?.(this.ctx, this);
  }

  private finish() {
    if (this.cleaned) return;
    this.cleaned = true;
    this.def.cleanup?.(this.ctx);
  }
}
