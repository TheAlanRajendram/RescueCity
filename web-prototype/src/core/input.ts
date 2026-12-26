import type { Action, Settings } from "./settings";

const PAD_BUTTONS: Partial<Record<Action, number[]>> = {
  handbrake: [0],
  horn: [1],
  use: [2],
  interact: [3],
  siren: [4],
  spikes: [5],
  map: [8],
  sprint: [10],
  camera: [11],
  retry: [12],
  decline: [14],
  accept: [15],
};

const DEADZONE = 0.18;
const dz = (v: number) => (Math.abs(v) < DEADZONE ? 0 : (v - Math.sign(v) * DEADZONE) / (1 - DEADZONE));

/** Unified keyboard / mouse / gamepad input with per-frame edge detection. */
export class Input {
  private down = new Set<string>();
  private pressedCodes = new Set<string>();
  private padNow: boolean[] = [];
  private padPrev: boolean[] = [];
  private padAxes: number[] = [0, 0, 0, 0];
  private padTriggers = [0, 0];
  private mouseDX = 0;
  private mouseDY = 0;
  private captureCb: ((code: string) => void) | null = null;
  pauseRequested = false;
  pointerLocked = false;
  usingGamepad = false;
  enabled = true;

  constructor(
    canvas: HTMLCanvasElement,
    private settings: Settings,
  ) {
    window.addEventListener("keydown", (e) => {
      if (this.captureCb) {
        e.preventDefault();
        const cb = this.captureCb;
        this.captureCb = null;
        if (e.code !== "Escape") cb(e.code);
        return;
      }
      if (e.code === "Escape" || e.code === "KeyP") {
        this.pauseRequested = true;
        return;
      }
      if (["Space", "ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight", "Tab"].includes(e.code)) e.preventDefault();
      if (!this.down.has(e.code)) this.pressedCodes.add(e.code);
      this.down.add(e.code);
      this.usingGamepad = false;
    });
    window.addEventListener("keyup", (e) => this.down.delete(e.code));
    window.addEventListener("blur", () => this.down.clear());
    canvas.addEventListener("mousedown", (e) => {
      const code = `Mouse${e.button}`;
      if (this.captureCb) {
        const cb = this.captureCb;
        this.captureCb = null;
        cb(code);
        return;
      }
      if (!this.pointerLocked && this.enabled) {
        // requestPointerLock returns a promise in newer browsers that rejects e.g. when re-locking
        // too soon after Esc; that is harmless, so swallow it instead of logging an error.
        try {
          const r = canvas.requestPointerLock?.() as unknown as Promise<void> | undefined;
          if (r && typeof r.catch === "function") r.catch(() => {});
        } catch {
          // Pointer lock unsupported (e.g. some mobile browsers): mouse-look just stays off.
        }
        return;
      }
      if (!this.down.has(code)) this.pressedCodes.add(code);
      this.down.add(code);
    });
    window.addEventListener("mouseup", (e) => this.down.delete(`Mouse${e.button}`));
    canvas.addEventListener("contextmenu", (e) => e.preventDefault());
    document.addEventListener("pointerlockchange", () => {
      this.pointerLocked = document.pointerLockElement === canvas;
    });
    document.addEventListener("pointerlockerror", () => {
      this.pointerLocked = false;
    });
    window.addEventListener("mousemove", (e) => {
      if (!this.pointerLocked) return;
      this.mouseDX += e.movementX;
      this.mouseDY += e.movementY;
    });
  }

  setSettings(s: Settings) {
    this.settings = s;
  }

  /** Captures the next key or mouse button (used for remapping). */
  captureNext(cb: (code: string) => void) {
    this.captureCb = cb;
  }

  releasePointer() {
    if (document.pointerLockElement) document.exitPointerLock();
  }

  update() {
    this.padPrev = this.padNow;
    this.padNow = [];
    const pads = navigator.getGamepads ? navigator.getGamepads() : [];
    const pad = [...pads].find((p) => p && p.connected);
    if (pad) {
      this.padNow = pad.buttons.map((b) => b.pressed);
      this.padAxes = [dz(pad.axes[0] ?? 0), dz(pad.axes[1] ?? 0), dz(pad.axes[2] ?? 0), dz(pad.axes[3] ?? 0)];
      this.padTriggers = [pad.buttons[6]?.value ?? 0, pad.buttons[7]?.value ?? 0];
      if (this.padNow.some(Boolean) || this.padAxes.some((a) => a !== 0)) this.usingGamepad = true;
      if (this.padNow[9] && !this.padPrev[9]) this.pauseRequested = true;
    } else {
      this.padAxes = [0, 0, 0, 0];
      this.padTriggers = [0, 0];
    }
  }

  /** Call at the end of each frame to reset edge-triggered state. */
  endFrame() {
    this.pressedCodes.clear();
    this.mouseDX = 0;
    this.mouseDY = 0;
  }

  isDown(action: Action): boolean {
    if (!this.enabled) return false;
    if (this.settings.bindings[action].some((c) => this.down.has(c))) return true;
    return (PAD_BUTTONS[action] ?? []).some((b) => this.padNow[b]);
  }

  pressed(action: Action): boolean {
    if (!this.enabled) return false;
    if (this.settings.bindings[action].some((c) => this.pressedCodes.has(c))) return true;
    return (PAD_BUTTONS[action] ?? []).some((b) => this.padNow[b] && !this.padPrev[b]);
  }

  padPressed(button: number): boolean {
    return !!this.padNow[button] && !this.padPrev[button];
  }

  /** Movement vector: x = right, y = forward. */
  get move(): { x: number; y: number } {
    if (!this.enabled) return { x: 0, y: 0 };
    let x = (this.isDown("right") ? 1 : 0) - (this.isDown("left") ? 1 : 0);
    let y = (this.isDown("forward") ? 1 : 0) - (this.isDown("back") ? 1 : 0);
    if (this.padAxes[0] || this.padAxes[1]) {
      x = this.padAxes[0];
      y = -this.padAxes[1];
    }
    return { x, y };
  }

  get throttle(): number {
    if (!this.enabled) return 0;
    return Math.max(this.isDown("forward") ? 1 : 0, this.padTriggers[1]);
  }

  get brake(): number {
    if (!this.enabled) return 0;
    return Math.max(this.isDown("back") ? 1 : 0, this.padTriggers[0]);
  }

  get steer(): number {
    if (!this.enabled) return 0;
    const keys = (this.isDown("right") ? 1 : 0) - (this.isDown("left") ? 1 : 0);
    return keys !== 0 ? keys : this.padAxes[0];
  }

  /** Camera look delta in radians for this frame. */
  look(dt: number): { x: number; y: number } {
    if (!this.enabled) return { x: 0, y: 0 };
    const s = this.settings.mouseSensitivity;
    const inv = this.settings.invertY ? -1 : 1;
    return {
      x: this.mouseDX * 0.0025 * s + this.padAxes[2] * dt * 2.6 * s,
      y: (this.mouseDY * 0.0025 * s + this.padAxes[3] * dt * 2.0 * s) * inv,
    };
  }

  get hasLookInput(): boolean {
    return this.mouseDX !== 0 || this.mouseDY !== 0 || this.padAxes[2] !== 0 || this.padAxes[3] !== 0;
  }
}
