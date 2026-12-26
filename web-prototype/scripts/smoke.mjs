// Boots the production build in a real browser, starts a new game and checks for runtime errors.
// Usage: npm run build && npm run test:smoke   (optionally: node scripts/smoke.mjs <url> [--headed] [--shots])
import { spawn } from "node:child_process";
import { mkdirSync } from "node:fs";
import { chromium } from "playwright-core";

const args = process.argv.slice(2);
const headed = args.includes("--headed");
const shots = args.includes("--shots");
let url = args.find((a) => a.startsWith("http"));
let server = null;

async function startServer() {
  const port = 4179;
  const outDir = process.env.SMOKE_OUTDIR ?? "dist";
  server = spawn(process.execPath, ["node_modules/vite/bin/vite.js", "preview", "--outDir", outDir, "--port", String(port), "--strictPort", "--bypass-lock"], {
    stdio: "pipe",
  });
  await new Promise((resolve, reject) => {
    const t = setTimeout(() => reject(new Error("preview server timeout")), 30000);
    server.stdout.on("data", (d) => {
      if (String(d).includes(String(port))) {
        clearTimeout(t);
        resolve();
      }
    });
  });
  return `http://localhost:${port}/`;
}

const errors = [];
const fail = (msg) => {
  console.error("SMOKE FAIL:", msg);
  process.exitCode = 1;
};

try {
  if (!url) url = await startServer();
  mkdirSync("test-results", { recursive: true });
  const browser = await chromium.launch({
    channel: process.env.SMOKE_CHANNEL ?? "msedge",
    headless: !headed,
    args: ["--use-angle=swiftshader", "--enable-unsafe-swiftshader", "--ignore-gpu-blocklist", "--enable-unsafe-webgpu"],
  });
  const page = await browser.newPage({ viewport: { width: 1280, height: 720 } });
  page.on("pageerror", (e) => errors.push(`pageerror: ${e.message}`));
  page.on("console", (m) => {
    if (m.type() === "error") errors.push(`console: ${m.text()}`);
  });
  await page.addInitScript(([renderer, quality]) => {
    localStorage.setItem("rescue-city-settings", JSON.stringify({ quality, renderer }));
  }, [process.env.SMOKE_RENDERER ?? "webgl2", process.env.SMOKE_QUALITY ?? "low"]);
  await page.goto(url);
  await page.waitForSelector("#menu .btn", { timeout: 120000 });
  if (shots) await page.screenshot({ path: "test-results/01-title.png" });

  await page.getByText("New Game / Load").click();
  await page.locator(".slot").first().getByText("New Game").click();
  await page.waitForSelector("#hud:not(.hidden)", { timeout: 30000 });
  await page.waitForSelector("#dialog:not(.hidden)", { timeout: 10000 });
  await page.waitForTimeout(400);
  await page.keyboard.press("Digit1");
  await page.waitForTimeout(1500);
  if (shots) await page.screenshot({ path: "test-results/02-start.png" });

  const state = await page.evaluate(() => {
    const g = window.game;
    return { mode: g.mode, x: g.player.x, z: g.player.z, vehicles: g.allVehicles.length, role: g.player.role, renderer: g.rendererName };
  });
  if (state.mode !== "play") fail(`expected play mode, got ${state.mode}`);

  // Walk towards the police car, get in and drive a little.
  await page.evaluate(() => {
    const g = window.game;
    const v = g.serviceVehicles.get("police");
    g.player.teleport(v.x - 3, v.z, 0);
  });
  await page.waitForTimeout(300);
  await page.keyboard.press("KeyE");
  await page.waitForTimeout(500);
  const inCar = await page.evaluate(() => !!window.game.player.vehicle);
  if (!inCar) fail("player did not enter the police car");
  await page.keyboard.down("KeyW");
  await page.waitForTimeout(2500);
  await page.keyboard.up("KeyW");
  const moved = await page.evaluate(() => window.game.player.vehicle?.speedKmh ?? 0);
  if (moved < 5) fail(`car did not move (speed ${moved})`);
  if (shots) await page.screenshot({ path: "test-results/03-driving.png" });

  // Start every mission type briefly to make sure they boot and tick without errors.
  const kinds = [["police", 0], ["police", 1], ["police", 2], ["fire", 0], ["fire", 1], ["fire", 2], ["medic", 0]];
  for (const [role, i] of kinds) {
    await page.evaluate(([r, k]) => window.game.debugStartCall(r, k), [role, i]);
    // Instant steps can leave the objective empty for a frame, so poll for a few seconds.
    let obj = null;
    for (let t = 0; t < 30 && !obj; t++) {
      await page.waitForTimeout(t === 0 ? 1200 : 100);
      obj = await page.evaluate(() => window.game.missions.objective?.text ?? null);
    }
    if (!obj) {
      const diag = await page.evaluate(() => {
        const g = window.game;
        const r = g.missions.runner;
        return { mode: g.mode, state: r?.state, step: r?.step.id, retry: !!g.missions.retryAvailable, dialog: g.dialog.isOpen };
      });
      fail(`mission ${role}#${i} has no objective ${JSON.stringify(diag)}`);
    }
    if (shots) await page.screenshot({ path: `test-results/05-mission-${role}-${i}.png` });
  }
  for (let i = 0; i < 4; i++) {
    await page.evaluate((k) => window.game.debugStartStory(k), i);
    await page.waitForTimeout(800);
    await page.evaluate(() => window.game.dialog.isOpen && window.game.dialog.pick(0));
    await page.waitForTimeout(400);
  }
  await page.evaluate(() => window.game.missions.abort());

  await page.keyboard.press("Escape");
  await page.waitForSelector("#menu .btn", { timeout: 5000 });
  if (shots) await page.screenshot({ path: "test-results/04-pause.png" });

  await browser.close();
  console.log("Smoke state:", JSON.stringify(state));
} catch (e) {
  fail(e instanceof Error ? e.stack : String(e));
} finally {
  server?.kill();
  const relevant = errors.filter((e) => !/favicon|GPU stall|WebGL warning|Automatic fallback to software WebGL/i.test(e));
  if (relevant.length) {
    console.error(relevant.join("\n"));
    fail(`${relevant.length} browser error(s)`);
  }
  if (!process.exitCode) console.log("SMOKE OK");
  process.exit(process.exitCode ?? 0);
}
