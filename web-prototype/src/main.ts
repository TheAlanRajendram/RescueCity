import type { AbstractEngine } from "@babylonjs/core";
import "./ui/style.css";
import { detectQuality, loadSettings, type Renderer, type Settings } from "./core/settings";
import { Game } from "./game";

// Engines are loaded on demand so WebGL-only browsers never download the WebGPU engine.
const loadWebGPU = () => import("@babylonjs/core/Engines/webgpuEngine.js");
const loadWebGL = () => import("@babylonjs/core/Engines/engine.js");

interface CreatedEngine {
  engine: AbstractEngine;
  name: string;
  canvas: HTMLCanvasElement;
}

async function createEngine(canvas: HTMLCanvasElement, renderer: Renderer): Promise<CreatedEngine> {
  if (renderer !== "webgl2" && typeof navigator !== "undefined" && "gpu" in navigator) {
    let gpuEngine: AbstractEngine | null = null;
    try {
      const { WebGPUEngine } = await loadWebGPU();
      if (await WebGPUEngine.IsSupportedAsync) {
        const engine = new WebGPUEngine(canvas, { antialias: true, stencil: true, powerPreference: "high-performance" });
        gpuEngine = engine;
        await Promise.race([
          engine.initAsync(),
          new Promise((_, reject) => setTimeout(() => reject(new Error("WebGPU init timeout")), 10000)),
        ]);
        return { engine, name: "WebGPU", canvas };
      }
    } catch (e) {
      console.warn("WebGPU unavailable, falling back to WebGL2", e);
      if (gpuEngine) {
        try {
          gpuEngine.dispose();
        } catch {
          // ignore – we are replacing the canvas anyway
        }
        // A canvas keeps its first context type forever, so WebGL needs a fresh canvas element.
        const fresh = canvas.cloneNode(false) as HTMLCanvasElement;
        canvas.replaceWith(fresh);
        canvas = fresh;
      }
    }
  }
  const { Engine } = await loadWebGL();
  const engine = new Engine(canvas, true, { stencil: true, powerPreference: "high-performance", preserveDrawingBuffer: false }, true);
  return { engine, name: engine.webGLVersion >= 2 ? "WebGL2" : "WebGL1", canvas };
}

/** Refines the "Auto" quality preset now that we know which GPU we got. */
function refineAutoQuality(settings: Settings, engine: AbstractEngine) {
  if (!settings.autoQuality) return;
  let gpu = "";
  try {
    const info = (engine as unknown as { getGlInfo?: () => { vendor: string; renderer: string; version: string } }).getGlInfo?.();
    if (info) gpu = `${info.vendor} ${info.renderer} ${info.version}`;
  } catch {
    // Some browsers hide GPU details; the CPU/memory heuristic still applies.
  }
  settings.quality = detectQuality(gpu);
}

async function main() {
  const bar = document.getElementById("loading-bar")!;
  const tip = document.getElementById("loading-tip")!;
  const settings = loadSettings();
  const { engine, name, canvas } = await createEngine(document.getElementById("game") as HTMLCanvasElement, settings.renderer);
  refineAutoQuality(settings, engine);
  const game = await Game.create(engine, canvas, settings, name, (p, text) => {
    bar.style.width = `${Math.round(p * 100)}%`;
    tip.textContent = text;
  });
  document.getElementById("loading")!.remove();
  game.showTitle();
  (window as unknown as { game: Game }).game = game;
}

main().catch((e) => {
  console.error(e);
  const tip = document.getElementById("loading-tip");
  if (tip) tip.textContent = `Sorry, something went wrong while starting the game: ${e instanceof Error ? e.message : e}. Try reloading, or set Renderer to WebGL 2 in settings.`;
});
