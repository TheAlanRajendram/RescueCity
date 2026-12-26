export type Quality = "low" | "medium" | "high" | "ultra";
export type Renderer = "auto" | "webgl2" | "webgpu";

export type Action =
  | "forward"
  | "back"
  | "left"
  | "right"
  | "handbrake"
  | "sprint"
  | "interact"
  | "use"
  | "siren"
  | "horn"
  | "spikes"
  | "accept"
  | "decline"
  | "map"
  | "camera"
  | "retry";

export const ACTION_LABELS: Record<Action, string> = {
  forward: "Forward / Accelerate",
  back: "Back / Brake / Reverse",
  left: "Left / Steer left",
  right: "Right / Steer right",
  handbrake: "Handbrake / Jump",
  sprint: "Sprint",
  interact: "Interact / Enter-Exit vehicle",
  use: "Use tool (hose, radar)",
  siren: "Siren on/off",
  horn: "Horn",
  spikes: "Drop spike strip",
  accept: "Accept dispatch call",
  decline: "Decline dispatch call",
  map: "City map",
  camera: "Look behind / reset camera",
  retry: "Retry mission",
};

export const DEFAULT_BINDINGS: Record<Action, string[]> = {
  forward: ["KeyW", "ArrowUp"],
  back: ["KeyS", "ArrowDown"],
  left: ["KeyA", "ArrowLeft"],
  right: ["KeyD", "ArrowRight"],
  handbrake: ["Space"],
  sprint: ["ShiftLeft", "ShiftRight"],
  interact: ["KeyE", "Enter"],
  use: ["KeyF", "Mouse0"],
  siren: ["KeyQ"],
  horn: ["KeyH"],
  spikes: ["KeyG"],
  accept: ["KeyY"],
  decline: ["KeyN"],
  map: ["KeyM"],
  camera: ["KeyC"],
  retry: ["KeyR"],
};

export interface Settings {
  quality: Quality;
  /** When true, `quality` is picked automatically from a device heuristic on every start. */
  autoQuality: boolean;
  /** Lower the render resolution automatically when frames take too long. */
  dynamicResolution: boolean;
  renderer: Renderer;
  masterVolume: number;
  musicVolume: number;
  sfxVolume: number;
  mouseSensitivity: number;
  invertY: boolean;
  showFps: boolean;
  bindings: Record<Action, string[]>;
}

const KEY = "rescue-city-settings";

export function defaultSettings(): Settings {
  return {
    quality: "medium",
    autoQuality: true,
    dynamicResolution: true,
    renderer: "auto",
    masterVolume: 0.8,
    musicVolume: 0.5,
    sfxVolume: 0.8,
    mouseSensitivity: 1,
    invertY: false,
    showFps: false,
    bindings: structuredClone(DEFAULT_BINDINGS),
  };
}

const QUALITIES: Quality[] = ["low", "medium", "high", "ultra"];

export function loadSettings(): Settings {
  const base = defaultSettings();
  let s = base;
  try {
    const raw = localStorage.getItem(KEY);
    if (raw) {
      const parsed = JSON.parse(raw) as Partial<Settings>;
      s = { ...base, ...parsed, bindings: { ...base.bindings, ...(parsed.bindings ?? {}) } };
      // Older saves only stored an explicit quality: respect that choice.
      if (parsed.autoQuality === undefined && parsed.quality) s.autoQuality = false;
    }
  } catch {
    s = base;
  }
  if (!QUALITIES.includes(s.quality)) {
    s.quality = "medium";
    s.autoQuality = true;
  }
  if (s.autoQuality) s.quality = detectQuality();
  return s;
}

export interface DeviceInfo {
  cores?: number;
  memoryGb?: number;
  mobile?: boolean;
  webgpu?: boolean;
  /** GPU renderer string (WebGL UNMASKED_RENDERER or WebGPU adapter description). */
  gpu?: string;
}

/** Reads what the browser tells us about the device (all fields optional). */
export function deviceInfo(gpu?: string): DeviceInfo {
  if (typeof navigator === "undefined") return { gpu };
  const nav = navigator as Navigator & { deviceMemory?: number; userAgentData?: { mobile?: boolean } };
  const ua = nav.userAgent ?? "";
  const mobile =
    nav.userAgentData?.mobile ?? (/Android|iPhone|iPad|iPod|Mobi/i.test(ua) || (/Macintosh/.test(ua) && (nav.maxTouchPoints ?? 0) > 1));
  return { cores: nav.hardwareConcurrency, memoryGb: nav.deviceMemory, mobile, webgpu: "gpu" in nav, gpu };
}

/** Heuristic quality preset for a device. Never picks "ultra" (that is an explicit opt-in). */
export function pickQuality(d: DeviceInfo): Quality {
  const gpu = (d.gpu ?? "").toLowerCase();
  if (/swiftshader|llvmpipe|software|basic render|microsoft basic/.test(gpu)) return "low";
  if (d.mobile) return "low";
  const cores = d.cores ?? 4;
  const mem = d.memoryGb ?? 8;
  if (cores <= 2 || mem <= 2) return "low";
  const integrated = /intel|uhd|iris|mali|adreno|powervr|radeon\(tm\) graphics|vega|apple m1(?! (pro|max|ultra))/.test(gpu);
  const discrete = /nvidia|geforce|rtx|gtx|radeon rx|radeon pro|apple m\d (pro|max|ultra)|arc a/.test(gpu);
  if (cores <= 4 || mem <= 4) return "medium";
  if (discrete) return "high";
  if (integrated) return "medium";
  return d.webgpu && cores >= 8 ? "high" : "medium";
}

let detected: Quality | null = null;

/**
 * Quality the "Auto" preset resolves to. Pass the GPU name once the engine exists to refine
 * the guess; later calls without arguments return the cached result.
 */
export function detectQuality(gpu?: string): Quality {
  if (gpu !== undefined || !detected) detected = pickQuality(deviceInfo(gpu));
  return detected;
}

export function saveSettings(s: Settings) {
  try {
    localStorage.setItem(KEY, JSON.stringify(s));
  } catch {
    // Storage can be unavailable (private mode); settings then last for the session only.
  }
}

export function keyLabel(code: string): string {
  if (code.startsWith("Key")) return code.slice(3);
  if (code.startsWith("Digit")) return code.slice(5);
  if (code === "Mouse0") return "Left Click";
  if (code === "Mouse2") return "Right Click";
  const special: Record<string, string> = {
    ArrowUp: "↑", ArrowDown: "↓", ArrowLeft: "←", ArrowRight: "→",
    ShiftLeft: "Shift", ShiftRight: "R-Shift", ControlLeft: "Ctrl", Space: "Space", Enter: "Enter",
  };
  return special[code] ?? code;
}
