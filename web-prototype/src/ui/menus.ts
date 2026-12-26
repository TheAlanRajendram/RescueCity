import { ACTION_LABELS, DEFAULT_BINDINGS, detectQuality, keyLabel, type Action, type Quality, type Renderer, type Settings } from "../core/settings";
import { ROLE_INFO, type Role } from "../core/types";
import { RANKS, UNLOCKS, rankIndex, roleLevel, totalXp, type ProgressData } from "../progression/progression";
import type { SaveSlot } from "../progression/save";

export interface MenuHost {
  settings: Settings;
  applySettings(s: Settings, rendererChanged: boolean): void;
  listSaves(): Promise<(SaveSlot | null)[]>;
  startGame(slot: number, fresh: boolean): void;
  deleteSave(slot: number): Promise<void>;
  resume(): void;
  saveNow(): Promise<void>;
  quitToTitle(): void;
  captureKey(cb: (code: string) => void): void;
  progress: ProgressData | null;
  rendererName: string;
  uiSound(name: "click" | "open" | "close"): void;
}

type Screen = () => void;

/** All full-screen menus. Supports mouse, keyboard (arrows/Enter/Esc) and gamepad. */
export class Menus {
  private root: HTMLElement;
  private stack: Screen[] = [];
  private onBack: (() => void) | null = null;
  inGame = false;

  constructor(
    ui: HTMLElement,
    private host: MenuHost,
  ) {
    this.root = document.createElement("div");
    this.root.id = "menu";
    this.root.className = "hidden";
    ui.appendChild(this.root);
    window.addEventListener("keydown", (e) => {
      if (!this.isOpen) return;
      if (e.code === "ArrowDown") {
        this.moveFocus(1);
        e.preventDefault();
      } else if (e.code === "ArrowUp") {
        this.moveFocus(-1);
        e.preventDefault();
      }
    });
  }

  get isOpen() {
    return !this.root.classList.contains("hidden");
  }

  close() {
    this.root.classList.add("hidden");
    this.root.innerHTML = "";
    this.stack = [];
  }

  /** Back action (Esc / gamepad B). Returns false if nothing to go back to. */
  back(): boolean {
    if (!this.isOpen) return false;
    if (this.stack.length > 1) {
      this.stack.pop();
      this.stack[this.stack.length - 1]();
      this.host.uiSound("close");
      return true;
    }
    if (this.onBack) {
      this.onBack();
      return true;
    }
    return false;
  }

  moveFocus(d: number) {
    const btns = [...this.root.querySelectorAll<HTMLElement>("button:not(:disabled), select, input")];
    if (!btns.length) return;
    const i = btns.indexOf(document.activeElement as HTMLElement);
    const next = btns[(i + d + btns.length) % btns.length];
    next.focus();
  }

  activateFocused() {
    const a = document.activeElement as HTMLElement | null;
    if (a && this.root.contains(a) && a instanceof HTMLButtonElement) a.click();
  }

  private push(screen: Screen) {
    this.stack.push(screen);
    screen();
  }

  private card(title: string, wide = false): HTMLElement {
    this.root.classList.remove("hidden");
    this.root.classList.toggle("ingame", this.inGame);
    this.root.innerHTML = "";
    const c = document.createElement("div");
    c.className = `menu-card panel interactive ${wide ? "wide" : ""}`;
    if (title) c.innerHTML = `<h2>${title}</h2>`;
    this.root.appendChild(c);
    return c;
  }

  private button(parent: HTMLElement, label: string, onClick: () => void, opts: { desc?: string; secondary?: boolean; disabled?: boolean; small?: boolean } = {}) {
    const b = document.createElement("button");
    b.className = `btn ${opts.secondary ? "secondary" : ""} ${opts.small ? "small" : ""}`;
    b.innerHTML = label + (opts.desc ? `<span class="desc">${opts.desc}</span>` : "");
    b.disabled = !!opts.disabled;
    b.onclick = () => {
      this.host.uiSound("click");
      onClick();
    };
    parent.appendChild(b);
    return b;
  }

  private focusFirst() {
    requestAnimationFrame(() => this.root.querySelector<HTMLElement>("button:not(:disabled)")?.focus());
  }

  // ---------- Title ----------
  showTitle() {
    this.inGame = false;
    this.stack = [];
    this.onBack = null;
    this.push(() => this.titleScreen());
  }

  private async titleScreen() {
    const c = this.card("");
    c.innerHTML = `<div class="logo" style="font-size:64px">RESCUE CITY<small>BE THE HERO</small></div>
      <p style="text-align:center">Drive the police car, fire truck and ambulance.<br/>Help people, put out fires and keep the city safe!</p>`;
    const saves = await this.host.listSaves();
    const latest = saves.filter((s): s is SaveSlot => !!s).sort((a, b) => b.savedAt - a.savedAt)[0];
    if (latest) {
      this.button(c, "▶ Continue", () => this.host.startGame(latest.slot, false), {
        desc: `Slot ${latest.slot + 1} • ${RANKS[rankIndex(totalXp(latest.data))].title} • ${totalXp(latest.data)} XP`,
      });
    }
    this.button(c, "★ New Game / Load", () => this.push(() => this.slotsScreen()), { desc: "Pick one of 3 save slots" });
    this.button(c, "⚙ Settings", () => this.push(() => this.settingsScreen()), { secondary: true });
    this.button(c, "🎮 How to Play", () => this.push(() => this.helpScreen()), { secondary: true });
    this.button(c, "ℹ Credits", () => this.push(() => this.creditsScreen()), { secondary: true });
    this.focusFirst();
  }

  private async slotsScreen() {
    const c = this.card("Save Slots", true);
    const grid = document.createElement("div");
    grid.className = "grid3";
    c.appendChild(grid);
    const saves = await this.host.listSaves();
    saves.forEach((s, i) => {
      const box = document.createElement("div");
      box.className = "slot";
      grid.appendChild(box);
      if (s) {
        const xp = totalXp(s.data);
        box.innerHTML = `<h3>Slot ${i + 1}</h3>
          <div>★ ${RANKS[rankIndex(xp)].title}</div>
          <div style="color:var(--muted);font-size:14px">${xp} XP • Story ${Math.min(s.data.story, 4)}/4<br/>${Math.round(s.data.playTime / 60)} min played<br/>${new Date(s.savedAt).toLocaleString()}</div>`;
        this.button(box, "▶ Play", () => this.host.startGame(i, false), { small: true });
        this.button(box, "🗑 Delete", async () => {
          if (confirm(`Delete save slot ${i + 1}?`)) {
            await this.host.deleteSave(i);
            this.slotsScreen();
          }
        }, { small: true, secondary: true });
      } else {
        box.innerHTML = `<h3>Slot ${i + 1}</h3><div style="color:var(--muted)">Empty</div>`;
        this.button(box, "★ New Game", () => this.host.startGame(i, true), { small: true });
      }
    });
    this.button(c, "← Back", () => this.back(), { secondary: true });
    this.focusFirst();
  }

  // ---------- Pause ----------
  showPause() {
    this.inGame = true;
    this.stack = [];
    this.onBack = () => this.host.resume();
    this.push(() => this.pauseScreen());
  }

  private pauseScreen() {
    const c = this.card("Paused");
    const p = this.host.progress;
    if (p) {
      const xp = totalXp(p);
      const info = document.createElement("p");
      info.innerHTML = `★ ${RANKS[rankIndex(xp)].title} • ${xp} XP • 🚓 Lv ${roleLevel(p.xp.police)} • 🚒 Lv ${roleLevel(p.xp.fire)} • 🚑 Lv ${roleLevel(p.xp.medic)}`;
      c.appendChild(info);
    }
    this.button(c, "▶ Resume", () => this.host.resume());
    this.button(c, "💾 Save Game", async () => {
      await this.host.saveNow();
    }, { secondary: true });
    this.button(c, "🏆 Unlocks & Ranks", () => this.push(() => this.unlocksScreen()), { secondary: true });
    this.button(c, "⚙ Settings", () => this.push(() => this.settingsScreen()), { secondary: true });
    this.button(c, "🎮 How to Play", () => this.push(() => this.helpScreen()), { secondary: true });
    this.button(c, "⏏ Save & Quit to Title", () => this.host.quitToTitle(), { secondary: true });
    this.focusFirst();
  }

  // ---------- Station ----------
  showStation(name: string, role: Role, options: { label: string; desc?: string; action: () => void; disabled?: boolean }[], onClose: () => void) {
    this.inGame = true;
    this.stack = [];
    this.onBack = onClose;
    this.push(() => {
      const c = this.card(`${ROLE_INFO[role].icon} ${name}`);
      for (const o of options) this.button(c, o.label, o.action, { desc: o.desc, disabled: o.disabled });
      this.button(c, "← Leave", onClose, { secondary: true });
      this.focusFirst();
    });
  }

  private unlocksScreen() {
    const c = this.card("Unlocks & Ranks", true);
    const p = this.host.progress;
    if (!p) return;
    const xp = totalXp(p);
    const r = rankIndex(xp);
    const ranks = document.createElement("p");
    ranks.innerHTML = RANKS.map((rk, i) => `${i <= r ? "★" : "☆"} ${rk.title} (${rk.xp} XP)`).join(" &nbsp; ");
    c.appendChild(ranks);
    for (const u of UNLOCKS) {
      const d = document.createElement("div");
      const has = p.unlocks.includes(u.id);
      d.className = `unlock ${has ? "" : "locked"}`;
      const req = u.role ? `${ROLE_INFO[u.role].icon} ${ROLE_INFO[u.role].name} level ${u.level}` : `Rank: ${RANKS[u.rank ?? 0].title}`;
      d.innerHTML = `<div><b>${has ? "✅" : "🔒"} ${u.name}</b><div style="color:var(--muted);font-size:14px">${u.description}</div></div><div style="font-size:13px;color:var(--muted)">${req}</div>`;
      c.appendChild(d);
    }
    this.button(c, "← Back", () => this.back(), { secondary: true });
    this.focusFirst();
  }

  // ---------- Settings ----------
  private settingsScreen() {
    const s = structuredClone(this.host.settings);
    const c = this.card("Settings", true);
    const row = (label: string, control: HTMLElement) => {
      const r = document.createElement("div");
      r.className = "row";
      r.innerHTML = `<label>${label}</label>`;
      r.appendChild(control);
      c.appendChild(r);
    };
    const select = <T extends string>(value: T, options: [T, string][], onChange: (v: T) => void) => {
      const sel = document.createElement("select");
      for (const [v, l] of options) {
        const o = document.createElement("option");
        o.value = v;
        o.textContent = l;
        o.selected = v === value;
        sel.appendChild(o);
      }
      sel.onchange = () => onChange(sel.value as T);
      return sel;
    };
    const slider = (value: number, min: number, max: number, step: number, onChange: (v: number) => void) => {
      const i = document.createElement("input");
      i.type = "range";
      i.min = String(min);
      i.max = String(max);
      i.step = String(step);
      i.value = String(value);
      i.oninput = () => onChange(Number(i.value));
      return i;
    };
    const check = (value: boolean, onChange: (v: boolean) => void) => {
      const i = document.createElement("input");
      i.type = "checkbox";
      i.checked = value;
      i.onchange = () => onChange(i.checked);
      return i;
    };
    const original = this.host.settings.renderer;
    const autoLabel = `Auto (recommended – ${detectQuality()} on this device)`;
    row(
      "Graphics quality",
      select<Quality | "auto">(s.autoQuality ? "auto" : s.quality, [["auto", autoLabel], ["low", "Low (fastest)"], ["medium", "Medium"], ["high", "High"], ["ultra", "Ultra (best looking)"]], (v) => {
        s.autoQuality = v === "auto";
        s.quality = v === "auto" ? detectQuality() : v;
      }),
    );
    row("Dynamic resolution (smoother on slow devices)", check(s.dynamicResolution, (v) => (s.dynamicResolution = v)));
    row(`Renderer (now: ${this.host.rendererName})`, select<Renderer>(s.renderer, [["auto", "Auto (WebGPU if available)"], ["webgl2", "WebGL 2"], ["webgpu", "WebGPU"]], (v) => (s.renderer = v)));
    row("Master volume", slider(s.masterVolume, 0, 1, 0.05, (v) => (s.masterVolume = v)));
    row("Music volume", slider(s.musicVolume, 0, 1, 0.05, (v) => (s.musicVolume = v)));
    row("Sound effects", slider(s.sfxVolume, 0, 1, 0.05, (v) => (s.sfxVolume = v)));
    row("Mouse / stick sensitivity", slider(s.mouseSensitivity, 0.3, 2.5, 0.1, (v) => (s.mouseSensitivity = v)));
    row("Invert camera Y", check(s.invertY, (v) => (s.invertY = v)));
    row("Show FPS", check(s.showFps, (v) => (s.showFps = v)));

    const h = document.createElement("h3");
    h.textContent = "Keyboard controls (click to change)";
    h.style.margin = "10px 0 0";
    c.appendChild(h);
    const grid = document.createElement("div");
    grid.className = "bindings";
    c.appendChild(grid);
    const renderBindings = () => {
      grid.innerHTML = "";
      for (const a of Object.keys(ACTION_LABELS) as Action[]) {
        const l = document.createElement("div");
        l.textContent = ACTION_LABELS[a];
        grid.appendChild(l);
        const b = document.createElement("button");
        b.className = "btn small secondary";
        b.textContent = s.bindings[a].map(keyLabel).join(" / ");
        b.onclick = () => {
          b.textContent = "Press a key…";
          this.host.captureKey((code) => {
            s.bindings[a] = [code, ...s.bindings[a].filter((k) => k !== code)].slice(0, 2);
            renderBindings();
          });
        };
        grid.appendChild(b);
      }
    };
    renderBindings();
    const actions = document.createElement("div");
    actions.className = "row";
    c.appendChild(actions);
    this.button(actions, "✔ Apply", () => {
      this.host.applySettings(s, s.renderer !== original);
      this.back();
    });
    this.button(actions, "↺ Reset keys", () => {
      s.bindings = structuredClone(DEFAULT_BINDINGS);
      renderBindings();
    }, { secondary: true });
    this.button(actions, "← Cancel", () => this.back(), { secondary: true });
    this.focusFirst();
  }

  private helpScreen() {
    const c = this.card("How to Play", true);
    c.insertAdjacentHTML(
      "beforeend",
      `<p>You are the hero of Rescue City! Walk to a <b>police car</b>, <b>fire truck</b> or <b>ambulance</b> and press <span class="key">E</span> to jump in. Your uniform changes to match. Answer 📻 dispatch calls, or visit a station (★ marker) for story missions.</p>
      <div class="help-grid">
        <div><h3>🚶 On foot</h3>WASD / Left stick – walk<br/>Shift – run<br/>Space – jump<br/>E – talk, enter vehicle, use<br/>F / Left click – spray hose</div>
        <div><h3>🚗 Driving</h3>W / RT – accelerate<br/>S / LT – brake & reverse<br/>A D – steer<br/>Space – handbrake<br/>Q – siren • H – horn • C – look back</div>
        <div><h3>📻 Missions</h3>Y – accept call • N – decline<br/>M – city map (click to set a GPS waypoint)<br/>R – retry a failed mission<br/>Esc / Start – pause</div>
        <div><h3>🚓 Police</h3>Stop speeders by bumping them or dropping spike strips (G) in front of their path. Pull cars over with your siren and talk to the driver.</div>
        <div><h3>🚒 Fire</h3>Drive to the fire, connect your hose to a hydrant, and spray the flames. Use the ladder to rescue people and cats!</div>
        <div><h3>🚑 Ambulance</h3>Pick up patients and drive them to the hospital. Drive smoothly – bumps make patients uncomfortable!</div>
      </div>
      <p>Nobody ever gets hurt in Rescue City: people always jump out of the way, and crashes just make sparks.</p>`,
    );
    this.button(c, "← Back", () => this.back(), { secondary: true });
    this.focusFirst();
  }

  private creditsScreen() {
    const c = this.card("Credits");
    c.insertAdjacentHTML(
      "beforeend",
      `<p><b>Rescue City</b> – an original kid-friendly open-world game.</p>
       <p>Built with Babylon.js (Apache-2.0), TypeScript and Vite. All 3D models, textures, music and sound effects are generated procedurally in code.</p>
       <p>Made for players under 15: no weapons, no violence, no chat, no ads, no purchases and no data collection. Progress is saved only in your browser.</p>`,
    );
    this.button(c, "← Back", () => this.back(), { secondary: true });
    this.focusFirst();
  }
}
