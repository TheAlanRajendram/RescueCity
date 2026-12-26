// Collects in-game CPU timings (game.profiler) while driving around.
// Usage: node scripts/perf.mjs <url> [seconds]   env: PERF_QUALITY (default medium), PERF_RENDERER (webgl2)
// Headless Edge renders with SwiftShader, so "render" ms and fps are not representative of real GPUs;
// the per-section update() CPU timings and draw-call counts are.
import { chromium } from "playwright-core";

const url = process.argv.find((a) => a.startsWith("http")) ?? "http://localhost:4194/";
const seconds = Number(process.argv.find((a) => /^\d+$/.test(a)) ?? 8);
const quality = process.env.PERF_QUALITY ?? "medium";
const renderer = process.env.PERF_RENDERER ?? "webgl2";

const browser = await chromium.launch({
  channel: process.env.SMOKE_CHANNEL ?? "msedge",
  headless: true,
  args: ["--use-angle=swiftshader", "--enable-unsafe-swiftshader", "--ignore-gpu-blocklist", "--enable-unsafe-webgpu"],
});
const page = await browser.newPage({ viewport: { width: 1280, height: 720 } });
const errors = [];
page.on("pageerror", (e) => errors.push(e.message));
await page.addInitScript(([q, r]) => {
  localStorage.setItem("rescue-city-settings", JSON.stringify({ quality: q, renderer: r, autoQuality: false, dynamicResolution: false, showFps: true }));
}, [quality, renderer]);
await page.goto(url);
await page.waitForSelector("#menu .btn", { timeout: 120000 });
await page.getByText("New Game / Load").click();
await page.locator(".slot").first().getByText("New Game").click();
await page.waitForSelector("#dialog:not(.hidden)", { timeout: 30000 });
await page.waitForTimeout(400);
await page.keyboard.press("Digit1");
await page.waitForTimeout(800);
await page.evaluate(() => {
  const g = window.game;
  const v = g.serviceVehicles.get("police");
  g.player.teleport(v.x - 3, v.z, 0);
});
await page.waitForTimeout(300);
await page.keyboard.press("KeyE");
await page.waitForTimeout(300);
await page.keyboard.down("KeyW");

const samples = [];
for (let i = 0; i < seconds; i++) {
  if (i % 3 === 1) await page.keyboard.down("KeyA");
  if (i % 3 === 2) await page.keyboard.up("KeyA");
  await page.waitForTimeout(1000);
  samples.push(
    await page.evaluate(() => {
      const g = window.game;
      const p = g.profiler;
      return { stats: p.stats.map((s) => [s.name, s.avg, s.max]), frameMs: p.frameMs, interval: p.intervalMs, draws: p.extra.draws ?? 0, cars: g.allVehicles.length, peds: g.peds.peds.length, meshes: g.scene.getActiveMeshes().length };
    }),
  );
}
await page.keyboard.up("KeyW");

// Micro-benchmarks of individual hot paths (ms per call).
const micro = await page.evaluate(() => {
  const g = window.game;
  const time = (fn, n = 200) => {
    const t0 = performance.now();
    for (let i = 0; i < n; i++) fn(i);
    return (performance.now() - t0) / n;
  };
  const p = g.player;
  const state = { x: p.x, z: p.z, heading: p.heading, camYaw: g.rig.yaw, markers: g.markers.markers, route: g.route, waypoint: g.waypoint };
  return {
    minimapDraw: time((i) => g.minimap.draw({ ...state, camYaw: state.camYaw + i * 0.01 })),
  };
});

const agg = new Map();
const tail = samples.slice(2);
for (const s of tail) for (const [n, avg] of s.stats) agg.set(n, (agg.get(n) ?? 0) + avg / tail.length);
const avg = (k) => tail.reduce((a, s) => a + s[k], 0) / tail.length;
console.log(JSON.stringify({
  quality,
  renderer,
  sections: Object.fromEntries([...agg].map(([k, v]) => [k, Number(v.toFixed(3))])),
  cpuMsPerFrame: Number(avg("frameMs").toFixed(2)),
  frameIntervalMs: Number(avg("interval").toFixed(1)),
  drawCalls: Math.round(avg("draws")),
  activeMeshes: Math.round(avg("meshes")),
  cars: tail.at(-1)?.cars,
  peds: tail.at(-1)?.peds,
  micro,
  errors,
}, null, 1));
await browser.close();
