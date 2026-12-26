/**
 * Tiny always-on CPU profiler for the game loop. Each frame is split into named sections with
 * `lap(name)`; averages/maxima are published once per `window` seconds. Costs a few
 * `performance.now()` calls per frame, so it can stay enabled in production.
 */
export interface SectionStats {
  name: string;
  avg: number;
  max: number;
}

export class Profiler {
  private last = 0;
  private acc = new Map<string, { sum: number; max: number }>();
  private frames = 0;
  private windowStart = 0;
  /** Latest published averages (ms per frame). */
  stats: SectionStats[] = [];
  /** Average total CPU ms per frame over the last window. */
  frameMs = 0;
  /** Average interval between frames (ms) over the last window. */
  intervalMs = 16.7;
  extra: Record<string, number> = {};
  private extraAcc: Record<string, number> = {};
  private lastFrameStart = 0;
  private intervalSum = 0;

  constructor(private readonly window = 1) {}

  /** Starts a new frame. */
  begin() {
    const now = performance.now();
    if (this.lastFrameStart) this.intervalSum += now - this.lastFrameStart;
    this.lastFrameStart = now;
    this.last = now;
    if (!this.windowStart) this.windowStart = now;
  }

  /** Attributes the time since the previous lap/begin to `name`. */
  lap(name: string) {
    const now = performance.now();
    const d = now - this.last;
    this.last = now;
    let s = this.acc.get(name);
    if (!s) this.acc.set(name, (s = { sum: 0, max: 0 }));
    s.sum += d;
    if (d > s.max) s.max = d;
  }

  /** Accumulates an arbitrary per-frame counter (e.g. draw calls), averaged per window. */
  count(name: string, value: number) {
    this.extraAcc[name] = (this.extraAcc[name] ?? 0) + value;
  }

  /** Ends the frame; returns true when new stats were published. */
  end(): boolean {
    this.frames++;
    const now = performance.now();
    if (now - this.windowStart < this.window * 1000) return false;
    const n = this.frames;
    const out: SectionStats[] = [];
    let total = 0;
    for (const [name, s] of this.acc) {
      out.push({ name, avg: s.sum / n, max: s.max });
      total += s.sum / n;
      s.sum = 0;
      s.max = 0;
    }
    this.stats = out;
    this.frameMs = total;
    this.intervalMs = this.intervalSum / n;
    this.extra = {};
    for (const k in this.extraAcc) {
      this.extra[k] = this.extraAcc[k] / n;
      this.extraAcc[k] = 0;
    }
    this.intervalSum = 0;
    this.frames = 0;
    this.windowStart = now;
    return true;
  }

  /** Forgets the frame-interval history (e.g. after the tab was hidden). */
  resetInterval() {
    this.lastFrameStart = 0;
  }

  /** Compact text summary used by the FPS overlay. */
  summary(): string {
    const parts = this.stats.filter((s) => s.avg >= 0.05).map((s) => `${s.name} ${s.avg.toFixed(1)}`);
    return parts.join(" · ");
  }
}
