import type { AbstractEngine } from "@babylonjs/core";
import type { Quality } from "./settings";

/** Highest device-pixel-ratio rendered per quality preset (crisp HiDPI costs 2-4× the pixels). */
const MAX_DPR: Record<Quality, number> = { low: 1, medium: 1.5, high: 2, ultra: 3 };
const MIN_SCALE = 0.5;
const STEP_DOWN = 0.1;
const STEP_UP = 0.05;

/**
 * Dynamic resolution: lowers the render resolution (via the engine's hardware scaling level) when
 * frames are consistently slower than ~50 fps and the GPU looks like the bottleneck, and raises it
 * again when there is headroom. Also caps the pixel ratio per quality preset.
 */
export class DynamicResolution {
  /** Fraction of the preset's native resolution currently rendered (0.5 .. 1). */
  scale = 1;
  enabled = true;
  private slow = 0;
  private fast = 0;
  private cooldown = 0;
  /** Scale that previously proved too expensive; don't climb back above it for a while. */
  private ceiling = 1;
  private ceilingTimer = 0;
  private lastLevel = -1;
  private blockTimer = 0;
  private pending: { before: number; scale: number } | null = null;

  constructor(
    private readonly engine: AbstractEngine,
    private quality: Quality,
  ) {
    this.apply();
  }

  setQuality(q: Quality) {
    this.quality = q;
    this.apply();
  }

  setEnabled(on: boolean) {
    this.enabled = on;
    if (!on) {
      this.scale = 1;
      this.ceiling = 1;
    }
    this.apply();
  }

  /** Hardware scaling level for the current preset/scale (1 = one render pixel per CSS pixel). */
  get level(): number {
    const dpr = typeof window === "undefined" ? 1 : window.devicePixelRatio || 1;
    const native = Math.min(dpr, MAX_DPR[this.quality]);
    return 1 / (native * this.scale);
  }

  /** Re-applies the scaling level (call after resize / DPR change). */
  apply() {
    const level = this.level;
    if (Math.abs(level - this.lastLevel) < 1e-4) return;
    this.lastLevel = level;
    this.engine.setHardwareScalingLevel(level);
  }

  /** Feeds one profiler window: average CPU ms per frame and average ms between frames. */
  sample(cpuMs: number, intervalMs: number, active: boolean) {
    if (this.ceilingTimer > 0 && --this.ceilingTimer === 0) this.ceiling = 1;
    if (this.blockTimer > 0) this.blockTimer--;
    if (!this.enabled || !active || (typeof document !== "undefined" && document.hidden)) {
      this.slow = this.fast = 0;
      return;
    }
    if (this.cooldown > 0) {
      this.cooldown--;
      return;
    }
    if (this.pending) {
      // Did the last step down actually help? If not, resolution isn't the bottleneck (CPU-bound
      // or the browser caps the frame rate, e.g. battery saver) – undo it and back off for a while.
      const { before, scale } = this.pending;
      this.pending = null;
      if (intervalMs > before * 0.93) {
        this.scale = scale;
        this.ceiling = 1;
        this.blockTimer = 60;
        this.apply();
        return;
      }
    }
    // GPU-bound when the frame interval is much longer than the CPU work we do per frame.
    const gpuBound = cpuMs < intervalMs * 0.75;
    if (intervalMs > 21 && gpuBound && this.blockTimer === 0) {
      this.fast = 0;
      if (++this.slow >= 2 && this.scale > MIN_SCALE) {
        this.pending = { before: intervalMs, scale: this.scale };
        this.ceiling = this.scale - STEP_UP / 2;
        this.ceilingTimer = 60;
        this.scale = Math.max(MIN_SCALE, Math.round((this.scale - STEP_DOWN) * 100) / 100);
        this.slow = 0;
        this.cooldown = 1;
        this.apply();
      }
    } else if (intervalMs < 17.8) {
      this.slow = 0;
      if (++this.fast >= 4 && this.scale < 1 && this.scale + STEP_UP <= this.ceiling) {
        this.scale = Math.min(1, Math.round((this.scale + STEP_UP) * 100) / 100);
        this.fast = 0;
        this.cooldown = 2;
        this.apply();
      }
    } else {
      this.slow = 0;
      this.fast = 0;
    }
  }
}
