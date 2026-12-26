// Captures review screenshots at a given quality: node scripts/shots.mjs [quality] [url]
import { spawn } from "node:child_process";
import { mkdirSync } from "node:fs";
import { chromium } from "playwright-core";

const quality = process.argv[2] ?? "high";
let url = process.argv[3];
let server = null;
if (!url) {
  server = spawn(process.execPath, ["node_modules/vite/bin/vite.js", "preview", "--port", "4181", "--strictPort"], { stdio: "pipe" });
  await new Promise((r) => server.stdout.on("data", (d) => String(d).includes("4181") && r()));
  url = "http://localhost:4181/";
}
mkdirSync("test-results", { recursive: true });
const browser = await chromium.launch({ channel: "msedge", headless: true, args: ["--use-angle=swiftshader", "--enable-unsafe-swiftshader", "--ignore-gpu-blocklist"] });
const page = await browser.newPage({ viewport: { width: 1280, height: 720 } });
page.on("pageerror", (e) => console.log("pageerror", e.message));
page.on("console", (m) => m.type() === "error" && console.log("console", m.text()));
await page.addInitScript((q) => localStorage.setItem("rescue-city-settings", JSON.stringify({ quality: q, renderer: "webgl2", showFps: true })), quality);
await page.goto(url);
await page.waitForSelector("#menu .btn", { timeout: 180000 });
await page.getByText("New Game / Load").click();
await page.locator(".slot").first().getByText(/New Game|Play/).first().click();
await page.waitForSelector("#hud:not(.hidden)");
for (let i = 0; i < 20; i++) {
  await page.waitForTimeout(400);
  const open = await page.evaluate(() => window.game.dialog.isOpen);
  if (open) {
    await page.waitForTimeout(400);
    await page.evaluate(() => window.game.dialog.pick(0));
    break;
  }
}
await page.waitForTimeout(300);

const scenes = [
  { name: "street-day", t: 10, setup: (g) => { const v = g.serviceVehicles.get("police"); g.enterVehicle(v); v.body.x = -186; v.body.z = 0; v.body.heading = 0; } },
  { name: "downtown", t: 15, setup: (g) => { const v = g.player.vehicle; v.body.x = 62; v.body.z = -120; v.body.heading = 0; } },
  { name: "firetruck", t: 17.5, setup: (g) => { const v = g.serviceVehicles.get("fire"); g.player.exit(); g.player.teleport(v.x - 6, v.z - 8, 0.5); } },
  { name: "night", t: 22, setup: (g) => { const v = g.serviceVehicles.get("police"); g.enterVehicle(v); v.body.x = -310; v.body.z = 0; v.body.heading = 0; v.sirenOn = true; } },
];
for (const s of scenes) {
  await page.evaluate(`(${s.setup.toString()})(window.game); window.game.env.timeOfDay = ${s.t};`);
  await page.waitForTimeout(4000);
  await page.screenshot({ path: `test-results/shot-${quality}-${s.name}.png` });
  console.log("shot", s.name, await page.evaluate(() => document.querySelector(".fps")?.textContent));
}
await browser.close();
server?.kill();
