// Automated playthrough: completes every mission (calls + story) through real game logic,
// checks XP / story progress, abort cleanup and retry.
// Usage: npx vite build --outDir dist-missions && node scripts/playthrough.mjs [url] [--only=medic,fire,...] [--headed]
// Keys for --only: medic, fire, cat, balcony, patrol, pursuit, lost, story1, story2, story3, story4, cleanup
import { spawn } from "node:child_process";
import { chromium } from "playwright-core";

const args = process.argv.slice(2);
const headed = args.includes("--headed");
const only = args.find((a) => a.startsWith("--only="))?.slice(7).split(",") ?? null;
let url = args.find((a) => a.startsWith("http"));
let server = null;

async function startServer() {
  const port = 4195;
  server = spawn(
    process.execPath,
    ["node_modules/vite/bin/vite.js", "preview", "--outDir", "dist-missions", "--port", String(port), "--strictPort", "--bypass-lock"],
    { stdio: "pipe" },
  );
  await new Promise((resolve, reject) => {
    const t = setTimeout(() => reject(new Error("preview server timeout")), 30000);
    server.stdout.on("data", (d) => {
      if (String(d).includes(String(port))) {
        clearTimeout(t);
        resolve();
      }
    });
    server.on("exit", (c) => reject(new Error(`preview server exited (${c})`)));
  });
  return `http://localhost:${port}/`;
}

process.on("exit", () => server?.kill());
if (!url) url = await startServer();
const browser = await chromium.launch({
  channel: "msedge",
  headless: !headed,
  args: ["--use-angle=swiftshader", "--enable-unsafe-swiftshader", "--ignore-gpu-blocklist"],
});
const page = await browser.newPage({ viewport: { width: 640, height: 360 } });
const errors = [];
page.on("pageerror", (e) => errors.push(e.message));
page.on("console", (m) => m.type() === "error" && errors.push(m.text()));
await page.addInitScript(() => localStorage.setItem("rescue-city-settings", JSON.stringify({ quality: "low", renderer: "webgl2" })));
await page.goto(url);
try {
  await page.waitForSelector("#menu .btn", { timeout: 180000 });
  await page.getByText("New Game / Load").click();
  await page.locator(".slot").nth(2).getByText(/New Game|Play/).first().click();
  await page.waitForSelector("#hud:not(.hidden)", { timeout: 60000 });
} catch (e) {
  console.log(`PLAYTHROUGH FAILED: game did not start (${e.message.split("\n")[0]})\n${errors.join("\n")}`);
  await browser.close();
  process.exit(1);
}

const sleep = (ms) => page.waitForTimeout(ms);
const ev = (fn, arg) => page.evaluate(fn, arg);
const step = () => ev(() => window.game.missions.runner?.step.id ?? null);
const state = () =>
  ev(() => ({
    step: window.game.missions.runner?.step.id ?? null,
    xp: { ...window.game.progress.xp },
    story: window.game.progress.story,
    active: window.game.missions.active,
    retry: !!window.game.missions.retryAvailable,
  }));
const diag = () =>
  ev(() => {
    const g = window.game;
    const r = g.missions.runner;
    return { mode: g.mode, step: r?.step.id ?? null, objective: g.missions.objective?.text ?? null, hud: g.missionHud?.text ?? null, retry: !!g.missions.retryAvailable, dialog: g.dialog.isOpen };
  });

const results = [];
function record(name, ok, info) {
  results.push({ name, ok, info });
  console.log(`${ok ? "PASS" : "FAIL"} ${name}: ${info}`);
}

async function closeDialogs(max = 10) {
  for (let i = 0; i < max; i++) {
    await sleep(350);
    const open = await ev(() => window.game.dialog.isOpen);
    if (!open) return;
    await ev(() => window.game.dialog.pick(0));
  }
}

async function waitStep(id, timeout = 45000) {
  const t0 = Date.now();
  while (Date.now() - t0 < timeout) {
    await closeDialogs(1);
    const s = await step();
    if (s === id) return;
    if (s === null) throw new Error(`mission ended while waiting for step "${id}"`);
    await sleep(150);
  }
  throw new Error(`timeout waiting for step "${id}"`);
}

async function press(code) {
  await page.keyboard.down(code);
  await sleep(120);
  await page.keyboard.up(code);
  await sleep(150);
}

async function enter(role) {
  await ev((r) => {
    const g = window.game;
    if (g.player.vehicle?.role === r) return;
    if (g.player.vehicle) g.player.exit();
    g.enterVehicle(g.nearestServiceVehicle(r));
  }, role);
  await sleep(300);
}

/** Moves the player's vehicle (or the player on foot) to a point. */
async function moveTo(x, z, heading = 0) {
  await ev(
    ([x, z, h]) => {
      const g = window.game;
      const v = g.player.vehicle;
      if (v) {
        v.body.x = x;
        v.body.z = z;
        v.body.heading = h;
        v.body.vx = v.body.vz = 0;
      } else g.player.teleport(x, z, h);
    },
    [x, z, heading],
  );
  await sleep(400);
}

async function exitVehicle() {
  await ev(() => window.game.player.vehicle && window.game.player.exit());
  await sleep(250);
}

const markerPos = (icon) =>
  ev((i) => {
    const m = [...window.game.markers.markers].reverse().find((mm) => mm.opts.icon === i);
    return m ? { x: m.x, z: m.z } : null;
  }, icon);

/** Walks to the newest marker with the icon and presses E (tries a few spots around it). */
async function useAt(icon) {
  await exitVehicle();
  const before = await step();
  for (const [ox, oz] of [[1, 1], [-1, 1], [1, -1], [-1, -1], [0, 0.6]]) {
    const p = await markerPos(icon);
    if (!p) throw new Error(`no ${icon} marker`);
    await moveTo(p.x + ox, p.z + oz);
    await press("KeyE");
    await sleep(300);
    if ((await ev(() => window.game.dialog.isOpen)) || (await step()) !== before) break;
  }
  await closeDialogs();
}

async function finish(name, before, extra = async () => "") {
  const t0 = Date.now();
  while (Date.now() - t0 < 60000) {
    await closeDialogs(1);
    const s = await state();
    if (!s.active) {
      const sum = (o) => Object.values(o).reduce((a, b) => a + b, 0);
      const gained = sum(s.xp) - sum(before.xp);
      const more = await extra(s);
      const ok = !s.retry && gained > 0 && !more.startsWith("!");
      record(name, ok, `+${gained} XP${more ? " " + more : ""}${s.retry ? " (mission failed)" : ""}`);
      return;
    }
    await sleep(300);
  }
  throw new Error("mission did not end");
}

async function mission(name, key, start, flow, extra) {
  if (only && !only.includes(key)) return;
  const before = await state();
  const t0 = Date.now();
  try {
    await start();
    await sleep(300);
    await closeDialogs();
    await flow();
    await finish(name, before, extra);
  } catch (e) {
    record(name, false, `${e.message} ${JSON.stringify(await diag().catch(() => null))}${errors.length ? "\n   last browser error: " + errors[errors.length - 1] : ""}`);
  }
  console.log(`   (${Math.round((Date.now() - t0) / 1000)} s)`);
  await ev(() => window.game.missions.abort());
  await closeDialogs();
}

// ---------------------------------------------------------------- flows
async function medicFlow() {
  await enter("medic");
  await waitStep("drive-patient");
  const spot = await markerPos("✚");
  await moveTo(spot.x, spot.z);
  await waitStep("help");
  await useAt("💬");
  await waitStep("get-medic");
  await enter("medic");
  await waitStep("to-hospital");
  const h = await markerPos("H");
  await moveTo(h.x, h.z, Math.PI);
}

async function fireFlow() {
  await enter("fire");
  await waitStep("drive-fire");
  const t = await markerPos("🔥");
  await moveTo(t.x, t.z);
  await waitStep("connect");
  await useAt("💧");
  await waitStep("extinguish");
  // Stand between the street and the hottest flame and spray at it.
  for (let i = 0; i < 150 && (await step()) === "extinguish"; i++) {
    await ev(() => {
      const g = window.game;
      const hot = g.fire.cells.reduce((a, b) => (b.intensity > a.intensity ? b : a));
      const hx = g.hose.x;
      const hz = g.hose.z;
      const dx = hx - hot.x;
      const dz = hz - hot.z;
      const d = Math.hypot(dx, dz) || 1;
      const k = Math.min(1, 8 / d);
      g.player.teleport(hot.x + dx * k + hot.nx * 1.5, hot.z + dz * k + hot.nz * 1.5, 0);
      const ch = g.player.character;
      g.rig.yaw = Math.atan2(hot.x - ch.x, hot.z - ch.z);
      g.rig.pitch = 0.05;
    });
    await page.keyboard.down("KeyF");
    await sleep(700);
    await page.keyboard.up("KeyF");
  }
}

async function ladderFlow() {
  await enter("fire");
  await waitStep("drive-rescue");
  const t = await markerPos("🐱").then((p) => p ?? markerPos("🆘"));
  // Park on open ground (not inside a building) ~7 m from the target, like a player would.
  const park = await ev(([tx, tz]) => {
    const w = window.game.world;
    for (let a = 0; a < Math.PI * 2; a += Math.PI / 8) {
      const x = tx + Math.sin(a) * 8;
      const z = tz + Math.cos(a) * 8;
      const fx = Math.sin(a + Math.PI / 2);
      const fz = Math.cos(a + Math.PI / 2);
      if (![-5, -2.5, 0, 2.5, 5].some((k) => w.pointInsideBox(x + fx * k, z + fz * k))) return { x, z, h: a + Math.PI / 2 };
    }
    return { x: tx + 7, z: tz + 3, h: 0 };
  }, [t.x, t.z]);
  await moveTo(park.x, park.z, park.h);
  await sleep(500);
  if ((await step()) === "park-truck") await moveTo(park.x, park.z, park.h);
  await waitStep("ladder");
  for (let i = 0; i < 6 && !(await ev(() => window.game.ladderMode)); i++) {
    await sleep(500);
    await press("KeyF");
  }
  if (!(await ev(() => window.game.ladderMode))) throw new Error(`ladder mode did not start (speed ${await ev(() => window.game.player.vehicle?.body.speed)})`);
  // Coarse-to-fine search of ladder settings using the HUD distance readout (what a player does by eye).
  const best = await ev(() => {
    const g = window.game;
    const v = g.player.vehicle;
    const r = g.missions.runner;
    const score = (y, p, e) => {
      v.ladderYaw = y;
      v.ladderPitch = Math.max(0, Math.min(1.25, p));
      v.ladderExtend = Math.max(0, Math.min(1, e));
      r.update(0);
      const txt = g.missionHud?.text ?? "";
      const m = /distance: ([\d.]+)/.exec(txt);
      return m ? Number(m[1]) : txt.includes("Close enough") ? 0 : 1e9;
    };
    let b = { d: 1e9, s: [0, 0, 0] };
    for (let y = -Math.PI; y < Math.PI; y += 0.1)
      for (let p = 0; p <= 1.25; p += 0.1)
        for (let e = 0; e <= 1; e += 0.1) {
          const d = score(y, p, e);
          if (d < b.d) b = { d, s: [y, p, e] };
        }
    const [y0, p0, e0] = b.s;
    for (let y = y0 - 0.1; y <= y0 + 0.1; y += 0.02)
      for (let p = p0 - 0.1; p <= p0 + 0.1; p += 0.02)
        for (let e = e0 - 0.1; e <= e0 + 0.1; e += 0.02) {
          const d = score(y, p, e);
          if (d < b.d) b = { d, s: [y, p, e] };
        }
    score(...b.s);
    return b;
  });
  if (best.d > 0) throw new Error(`ladder could not reach the target (best ${best.d})`);
  await sleep(300);
  await press("KeyE");
  await waitStep("lower");
  await ev(() => {
    const v = window.game.player.vehicle;
    v.ladderExtend = 0;
    v.ladderPitch = 0;
  });
}

async function patrolFlow(tutorial) {
  await enter("police");
  if (tutorial) {
    await waitStep("tutorial-drive");
    await press("KeyQ").catch(() => {});
    await ev(() => (window.game.player.vehicle.sirenOn = true));
  }
  await waitStep("catch-up");
  for (let i = 0; i < 40 && !["wait-stop", "ticket"].includes(await step()); i++) {
    await ev(() => {
      const g = window.game;
      const v = g.player.vehicle;
      const target = g.allVehicles.find((o) => o.tag === "speeder" || o.tag === "pulledOver");
      v.body.x = target.x - target.body.forwardX * 14;
      v.body.z = target.z - target.body.forwardZ * 14;
      v.body.heading = target.heading;
      v.body.vx = target.body.vx;
      v.body.vz = target.body.vz;
      v.sirenOn = true;
    });
    await sleep(400);
  }
  await waitStep("ticket", 120000);
  await ev(() => (window.game.player.vehicle.sirenOn = false));
  await useAt("💬");
}

async function pursuitFlow() {
  await enter("police");
  await waitStep("chase");
  // Catch up, drop a spike strip and bump the suspect until the driver gives up.
  await ev(() => {
    const g = window.game;
    const t = g.pursuitTarget;
    const v = g.player.vehicle;
    v.body.x = t.x - t.body.forwardX * 12;
    v.body.z = t.z - t.body.forwardZ * 12;
    v.body.heading = t.heading;
    g.deploySpikes();
  });
  for (let i = 0; i < 12 && (await step()) === "chase"; i++) {
    await ev(() => {
      const g = window.game;
      const t = g.pursuitTarget;
      const v = g.player.vehicle;
      v.body.x = t.x - t.body.forwardX * 10;
      v.body.z = t.z - t.body.forwardZ * 10;
      v.body.heading = t.heading;
      v.body.vx = v.body.vz = 0;
      g.onPursuitBump?.(8);
    });
    await sleep(500);
  }
  await waitStep("arrest", 60000);
  await useAt("💬");
}

async function lostFlow() {
  // The lost person is the last NPC spawned by the mission (index n + 1).
  const npcs0 = (await ev(() => window.game.npcs.length)) - 2;
  await waitStep("go");
  const t = await ev(() => window.game.markers.gpsTarget);
  await exitVehicle();
  await moveTo(t.x, t.z + 3);
  await waitStep("talk-parent");
  await useAt("💬");
  await waitStep("search");
  await ev((n) => {
    const g = window.game;
    const kid = g.npcs[n + 1];
    g.player.teleport(kid.x + 8, kid.z, 0);
  }, npcs0);
  await waitStep("found");
  await useAt("💬");
  await waitStep("return");
  // Walk a few steps so the child follows on foot…
  const kidStart = await ev((n) => ({ x: window.game.npcs[n + 1].x, z: window.game.npcs[n + 1].z }), npcs0);
  const home = await markerPos("♥");
  await ev(([hx, hz]) => {
    const g = window.game;
    const ch = g.player.character;
    const d = Math.hypot(hx - ch.x, hz - ch.z) || 1;
    g.player.teleport(ch.x + ((hx - ch.x) / d) * 4, ch.z + ((hz - ch.z) / d) * 4, 0);
  }, [home.x, home.z]);
  await sleep(4000);
  const moved = await ev(([n, s]) => Math.hypot(window.game.npcs[n + 1].x - s.x, window.game.npcs[n + 1].z - s.z), [npcs0, kidStart]);
  if (moved < 0.5) throw new Error("the lost person does not follow");
  // …then give them a ride back in the police car.
  await ev((n) => {
    const g = window.game;
    const kid = g.npcs[n + 1];
    const v = g.nearestServiceVehicle("police");
    v.body.x = kid.x + 3;
    v.body.z = kid.z;
    g.enterVehicle(v);
  }, npcs0);
  await sleep(1500);
  const riding = await ev((n) => !window.game.npcs[n + 1].visible, npcs0);
  if (!riding) throw new Error("the lost person did not get in the car");
  await moveTo(home.x + 4, home.z + 2);
  await sleep(1000);
}

// ---------------------------------------------------------------- run
const call = (role, idx) => () => ev(([r, i]) => window.game.debugStartCall(r, i), [role, idx]);
await closeDialogs();
await ev(() => {
  const g = window.game;
  g.progress.story = 0;
  g.updateStoryMarker();
});
const fpsSample = await ev(() => window.game.engine.getFps());
console.log(`fps ~${fpsSample.toFixed(1)}`);

await mission("Ambulance transport", "medic", call("medic", 0), medicFlow);
await mission("Building fire", "fire", call("fire", 0), fireFlow);
await mission("Ladder rescue (cat)", "cat", call("fire", 1), ladderFlow);
await mission("Ladder rescue (balcony)", "balcony", call("fire", 2), ladderFlow);
await mission("Speed patrol", "patrol", call("police", 1), () => patrolFlow(false));
await mission("Pursuit", "pursuit", call("police", 0), pursuitFlow);
await mission("Lost & found", "lost", call("police", 2), lostFlow);

// Story missions in order; checks that progress advances and the ★ marker moves.
const storyCheck = (idx) => async (s) => {
  const info = await ev(() => {
    const g = window.game;
    const m = g.storyMarker;
    return { story: g.progress.story, marker: m ? { x: m.x, z: m.z } : null, rain: g.env.targetRain };
  });
  if (info.story !== idx + 1) return `!story progress ${info.story}, expected ${idx + 1}`;
  if (idx < 3 && !info.marker) return "!story marker missing";
  if (idx === 3 && info.marker) return "!story marker should be gone";
  if (info.rain !== 0) return "!rain still on";
  void s;
  return `(story ${info.story}/4)`;
};
const story = (i) => () => ev((k) => window.game.debugStartStory(window.game.progress.story === k ? k : -1), i);
await mission("Story 1: First Day on the Job", "story1", story(0), () => patrolFlow(true), storyCheck(0));
await mission("Story 2: Here, Kitty Kitty!", "story2", story(1), ladderFlow, storyCheck(1));
await mission("Story 3: Helping Hands", "story3", story(2), medicFlow, storyCheck(2));
await mission(
  "Story 4: Storm Day",
  "story4",
  story(3),
  async () => {
    if ((await ev(() => window.game.env.targetRain)) !== 1) throw new Error("no storm");
    await fireFlow();
    await medicFlow();
    await pursuitFlow();
  },
  storyCheck(3),
);

// ---------------------------------------------------------------- abort cleanup & retry
if (!only || only.includes("cleanup")) {
  const snap = () =>
    ev(() => {
      const g = window.game;
      return {
        markers: g.markers.markers.length,
        npcs: g.npcs.length,
        interactions: g.interactions.items.size,
        fire: !!g.fire,
        hose: !!g.hose,
        ladderAllowed: g.ladderAllowed,
        ladderMode: g.ladderMode,
        pursuit: !!g.pursuitTarget,
        spikes: g.spikes.length,
        rain: g.env.targetRain,
        missionHud: !!g.missionHud,
        hooks: !!g.onPursuitBump || !!g.onPlayerImpact,
        tagged: g.allVehicles.filter((v) => v.tag).length,
      };
    });
  const base = await snap();
  const cases = [
    ["fire during extinguish", call("fire", 0), async () => {
      await enter("fire");
      await waitStep("drive-fire");
      const t = await markerPos("🔥");
      await moveTo(t.x, t.z);
      await waitStep("connect");
      await useAt("💧");
      await waitStep("extinguish");
    }],
    ["ladder in ladder mode", call("fire", 2), async () => {
      await enter("fire");
      await waitStep("drive-rescue");
      const t = await markerPos("🆘");
      await moveTo(t.x + 6, t.z + 2, 0);
      await waitStep("ladder");
      await press("KeyF");
    }],
    ["pursuit with spikes", call("police", 0), async () => {
      await enter("police");
      await waitStep("chase");
      await ev(() => window.game.deploySpikes());
    }],
    ["patrol catch-up", call("police", 1), async () => {
      await enter("police");
      await waitStep("catch-up");
    }],
    ["lost in search", call("police", 2), async () => await waitStep("go")],
    ["medic to hospital", call("medic", 0), async () => {
      await enter("medic");
      await waitStep("drive-patient");
    }],
    ["storm day start", () => ev(() => window.game.debugStartStory(3)), async () => await waitStep("get-fire")],
  ];
  for (const [name, start, flow] of cases) {
    try {
      await start();
      await sleep(300);
      await closeDialogs();
      await flow();
      await ev(() => window.game.missions.abort());
      await sleep(400);
      const after = await snap();
      const diff = Object.keys(base).filter((k) => base[k] !== after[k]);
      record(`Abort cleanup: ${name}`, diff.length === 0, diff.length ? diff.map((k) => `${k} ${base[k]}→${after[k]}`).join(", ") : "clean");
    } catch (e) {
      record(`Abort cleanup: ${name}`, false, `${e.message} ${JSON.stringify(await diag().catch(() => null))}`);
      await ev(() => window.game.missions.abort());
    }
    await closeDialogs();
  }
  // Retry after failing.
  try {
    await call("medic", 0)();
    await sleep(500);
    await ev(() => window.game.missions.runner.fail("Test failure"));
    await sleep(800);
    const failed = await state();
    await press("KeyR");
    await sleep(800);
    const retried = await state();
    record("Retry after failure", failed.retry && retried.active, `retry offered: ${failed.retry}, restarted: ${retried.active}`);
  } catch (e) {
    record("Retry after failure", false, e.message);
  }
  await ev(() => window.game.missions.abort());
}

console.log("progress:", JSON.stringify(await ev(() => ({ xp: window.game.progress.xp, story: window.game.progress.story, unlocks: window.game.progress.unlocks }))));
const relevant = errors.filter((e) => !/GPU stall|favicon|WebGL warning|Automatic fallback/i.test(e));
if (relevant.length) console.log("Browser errors:\n" + relevant.join("\n"));
const failed = results.filter((r) => !r.ok);
console.log(failed.length || relevant.length ? `PLAYTHROUGH FAILED (${failed.length} failing)` : `PLAYTHROUGH OK (${results.length} checks)`);
await browser.close();
server?.kill();
process.exit(failed.length || relevant.length ? 1 : 0);
