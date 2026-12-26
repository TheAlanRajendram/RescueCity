import { ROLE_INFO, type Role, type ToastKind } from "../core/types";
import { keyLabel, type Action, type Settings } from "../core/settings";

const el = <K extends keyof HTMLElementTagNameMap>(tag: K, cls?: string, parent?: HTMLElement, html?: string) => {
  const e = document.createElement(tag);
  if (cls) e.className = cls;
  if (html !== undefined) e.innerHTML = html;
  parent?.appendChild(e);
  return e;
};

export interface DispatchCard {
  title: string;
  body: string;
  role: Role;
  timeLeft: number;
  total: number;
}

/** DOM heads-up display. */
export class Hud {
  readonly root: HTMLElement;
  readonly minimapCanvas: HTMLCanvasElement;
  private roleBadge: HTMLElement;
  private roleTitle: HTMLElement;
  private rankEl: HTMLElement;
  private xpFill: HTMLElement;
  private levels: HTMLElement;
  private obj: HTMLElement;
  private objTitle: HTMLElement;
  private objText: HTMLElement;
  private objExtra: HTMLElement;
  private objTimer: HTMLElement;
  private objMeter: HTMLElement;
  private objMeterFill: HTMLElement;
  private speedPanel: HTMLElement;
  private speedVal: HTMLElement;
  private tools: HTMLElement;
  private radar: HTMLElement;
  private promptEl: HTMLElement;
  private toasts: HTMLElement;
  private dispatchEl: HTMLElement;
  private bannerEl: HTMLElement;
  private clock: HTMLElement;
  private fps: HTMLElement;
  private bannerTimer = 0;
  private last = new Map<string, string>();

  constructor(
    ui: HTMLElement,
    private settings: Settings,
  ) {
    this.root = el("div", "hidden", ui);
    this.root.id = "hud";
    const tl = el("div", "hud-tl panel", this.root);
    this.roleBadge = el("div", "role-badge", tl);
    const info = el("div", "role-info", tl);
    this.roleTitle = el("div", "title", info);
    this.rankEl = el("div", "rank", info);
    const bar = el("div", "xpbar", info);
    this.xpFill = el("div", "", bar);
    this.levels = el("div", "xp-levels", info);

    this.obj = el("div", "hud-tr panel hidden", this.root);
    this.objTitle = el("div", "obj-title", this.obj);
    this.objText = el("div", "obj-text", this.obj);
    this.objExtra = el("div", "obj-extra", this.obj);
    this.objMeter = el("div", "meter hidden", this.obj);
    this.objMeterFill = el("div", "", this.objMeter);
    this.objTimer = el("div", "obj-timer hidden", this.obj);
    this.clock = el("div", "hud-clock panel", this.root);

    const mm = el("div", "minimap-wrap", this.root);
    this.minimapCanvas = el("canvas", "", mm);
    this.minimapCanvas.width = 260;
    this.minimapCanvas.height = 260;

    this.speedPanel = el("div", "hud-br panel", this.root);
    this.speedVal = el("div", "speed", this.speedPanel);
    this.radar = el("div", "radar hidden", this.speedPanel);
    this.tools = el("div", "tools", this.speedPanel);

    this.promptEl = el("div", "prompt panel hidden", this.root);
    this.toasts = el("div", "toasts", this.root);
    this.dispatchEl = el("div", "dispatch panel hidden", this.root);
    this.bannerEl = el("div", "banner hidden", this.root);
    this.fps = el("div", "fps hidden", this.root);
    this.fps.style.whiteSpace = "pre-line";
  }

  setSettings(s: Settings) {
    this.settings = s;
  }

  key(action: Action): string {
    return keyLabel(this.settings.bindings[action][0] ?? "?");
  }

  show(v: boolean) {
    this.root.classList.toggle("hidden", !v);
  }

  private set(key: string, value: string, apply: () => void) {
    if (this.last.get(key) === value) return;
    this.last.set(key, value);
    apply();
  }

  setRole(role: Role, rankTitle: string, rankProgress: number, levels: Record<Role, number>) {
    const info = ROLE_INFO[role];
    this.set("role", role, () => {
      this.roleBadge.textContent = info.icon;
      this.roleBadge.style.setProperty("--role", info.color);
      this.roleTitle.textContent = info.title;
    });
    this.set("rank", rankTitle, () => (this.rankEl.textContent = `★ ${rankTitle}`));
    this.set("xp", rankProgress.toFixed(3), () => (this.xpFill.style.width = `${Math.round(rankProgress * 100)}%`));
    const lv = `🚓 Lv ${levels.police}   🚒 Lv ${levels.fire}   🚑 Lv ${levels.medic}`;
    this.set("levels", lv, () => (this.levels.textContent = lv));
  }

  setObjective(title: string | null, text = "", extra = "", timer: number | null = null, meter: { value: number; color: string } | null = null) {
    this.obj.classList.toggle("hidden", !title);
    if (!title) return;
    this.set("objTitle", title, () => (this.objTitle.textContent = title));
    this.set("objText", text, () => (this.objText.innerHTML = text));
    this.set("objExtra", extra, () => {
      this.objExtra.innerHTML = extra;
      this.objExtra.classList.toggle("hidden", !extra);
    });
    const ts = timer === null ? "" : `${Math.floor(timer / 60)}:${String(Math.floor(timer % 60)).padStart(2, "0")}`;
    this.set("timer", ts, () => {
      this.objTimer.classList.toggle("hidden", timer === null);
      this.objTimer.textContent = `⏱ ${ts}`;
      this.objTimer.classList.toggle("low", timer !== null && timer < 15);
    });
    const ms = meter ? `${meter.value.toFixed(2)}${meter.color}` : "";
    this.set("meter", ms, () => {
      this.objMeter.classList.toggle("hidden", !meter);
      if (meter) {
        this.objMeterFill.style.width = `${Math.round(Math.max(0, Math.min(1, meter.value)) * 100)}%`;
        this.objMeterFill.style.background = meter.color;
      }
    });
  }

  setVehicle(speedKmh: number | null, sirenOn: boolean, tools: string[], radar: string | null) {
    const s = speedKmh === null ? "" : String(Math.round(speedKmh));
    this.set("speed", s, () => {
      this.speedVal.innerHTML = speedKmh === null ? `🚶<small>on foot</small>` : `${s}<small>km/h</small>`;
    });
    const t = `${sirenOn}|${tools.join("|")}`;
    this.set("tools", t, () => {
      this.tools.innerHTML = "";
      if (speedKmh !== null) el("span", `chip ${sirenOn ? "on" : ""}`, this.tools, `🚨 Siren [${this.key("siren")}]`);
      for (const tool of tools) el("span", "chip", this.tools, tool);
    });
    this.set("radar", radar ?? "", () => {
      this.radar.classList.toggle("hidden", !radar);
      this.radar.textContent = radar ?? "";
    });
  }

  prompt(text: string | null, action: Action = "interact") {
    const v = text ? `${action}|${text}` : "";
    this.set("prompt", v, () => {
      this.promptEl.classList.toggle("hidden", !text);
      if (text) this.promptEl.innerHTML = `<span class="key">${this.key(action)}</span>${text}`;
    });
  }

  toast(text: string, kind: ToastKind = "info", ms = 3500) {
    const t = el("div", `toast panel ${kind}`, this.toasts, text);
    while (this.toasts.children.length > 4) this.toasts.firstChild?.remove();
    setTimeout(() => t.remove(), ms);
  }

  dispatch(card: DispatchCard | null) {
    if (!card) {
      this.set("dispatch", "", () => this.dispatchEl.classList.add("hidden"));
      return;
    }
    this.set("dispatch", card.title + card.body, () => {
      this.dispatchEl.classList.remove("hidden");
      this.dispatchEl.style.borderLeftColor = ROLE_INFO[card.role].color;
      this.dispatchEl.innerHTML = `
        <div class="head">📻 Dispatch • ${ROLE_INFO[card.role].icon} ${ROLE_INFO[card.role].name}</div>
        <div class="title">${card.title}</div>
        <div class="body">${card.body}</div>
        <div class="actions"><span><span class="key">${this.key("accept")}</span>Accept</span><span><span class="key">${this.key("decline")}</span>Decline</span></div>
        <div class="bar"></div>`;
    });
    const bar = this.dispatchEl.querySelector(".bar") as HTMLElement | null;
    if (bar) bar.style.transform = `scaleX(${Math.max(0, card.timeLeft / card.total)})`;
  }

  banner(big: string, sub: string, fail = false, ms = 3200) {
    this.bannerEl.className = `banner ${fail ? "fail" : ""}`;
    this.bannerEl.innerHTML = `<div class="big">${big}</div><div class="sub">${sub}</div>`;
    window.clearTimeout(this.bannerTimer);
    this.bannerTimer = window.setTimeout(() => this.bannerEl.classList.add("hidden"), ms);
  }

  setClock(hours: number, rain: boolean) {
    const h = Math.floor(hours);
    const m = Math.floor((hours - h) * 60);
    const icon = rain ? "🌧️" : h >= 6 && h < 19 ? "☀️" : "🌙";
    const s = `${icon} ${String(h).padStart(2, "0")}:${String(Math.floor(m / 10) * 10).padStart(2, "0")}`;
    this.set("clock", s, () => (this.clock.textContent = s));
  }

  setFps(fps: number | null, extra = "", detail = "") {
    this.fps.classList.toggle("hidden", fps === null);
    if (fps !== null) this.fps.textContent = `${Math.round(fps)} fps ${extra}${detail ? `\n${detail}` : ""}`;
  }
}
