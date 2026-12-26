import {
  Color3,
  MeshBuilder,
  PointLight,
  Scene,
  SpotLight,
  StandardMaterial,
  Vector3,
  type AbstractEngine,
  type Mesh,
} from "@babylonjs/core";
import { EventBus } from "./core/events";
import { ROLE_INFO, type GameEvents, type Role, type ToastKind } from "./core/types";
import { Input } from "./core/input";
import { saveSettings, type Settings } from "./core/settings";
import { ShadowHooks } from "./core/shadowHooks";
import { Profiler } from "./core/profiler";
import { DynamicResolution } from "./core/resolution";
import { CameraRig } from "./core/cameraRig";
import { Rng } from "./core/rng";
import { dist, dist2, type Vec2 } from "./core/math";
import { generateCity, stationFor, type City } from "./world/cityGen";
import { buildCity, type CityVisuals } from "./world/cityBuilder";
import { Environment } from "./world/environment";
import { CollisionWorld } from "./physics/collision";
import { resolveCarPair } from "./physics/carBody";
import { VehicleMeshFactory } from "./entities/vehicleMeshes";
import { Vehicle } from "./entities/vehicle";
import { SERVICE_MODEL, VEHICLE_SPECS } from "./entities/vehicleTypes";
import { Character, CharacterFactory, type Look, type Pose } from "./entities/character";
import { Player } from "./entities/player";
import { TrafficSystem, type AiState } from "./ai/traffic";
import { PedestrianSystem } from "./ai/pedestrians";
import { AmbientLife } from "./ai/ambient";
import { routeBetween } from "./ai/roadGraph";
import { MarkerSystem, type Marker } from "./gameplay/markers";
import { InteractionSystem } from "./gameplay/interactions";
import { Effects } from "./gameplay/effects";
import type { FireSim } from "./gameplay/fireSim";
import { MissionManager } from "./gameplay/missionManager";
import { Dispatch } from "./gameplay/dispatch";
import { CALL_GENERATORS } from "./missions/calls";
import { STORY } from "./missions/story";
import { AudioSystem } from "./audio/audio";
import { Hud } from "./ui/hud";
import { Minimap, drawBigMap, fromMap, renderCityMap } from "./ui/minimap";
import { Menus, type MenuHost } from "./ui/menus";
import { Dialog, type DialogChoice } from "./ui/dialog";
import { SaveStore, type SaveSlot } from "./progression/save";
import { addXp, hasUnlock, newProgress, rankIndex, RANKS, roleLevel, totalXp, type ProgressData } from "./progression/progression";

type Mode = "title" | "play" | "pause" | "map" | "dialog";

/** [moving cars, pedestrians, curb-parked cars] per quality level. */
const QUALITY_DENSITY = { low: [18, 26, 10], medium: [26, 40, 16], high: [34, 56, 22], ultra: [42, 72, 28] } as const;
const TITLE_TARGET = new Vector3(0, 20, 0);
const ORIGIN = new Vector3(0, 0, 0);
const SIREN_RED = new Color3(1, 0.1, 0.1);
const SIREN_BLUE = new Color3(0.15, 0.3, 1);

const TIPS = [
  "Tip: Press E next to a fire truck, police car or ambulance to jump in!",
  "Tip: Turn on your siren with Q – cars will pull over to let you pass.",
  "Tip: Drive smoothly with patients on board for bonus XP.",
  "Tip: Press M to open the city map and click to set a GPS waypoint.",
  "Tip: In Rescue City nobody gets hurt – people always jump out of the way!",
];

export interface SpikeStrip {
  x: number;
  z: number;
  heading: number;
  mesh: Mesh;
  life: number;
}

export class Game implements MenuHost {
  readonly events = new EventBus<GameEvents>();
  readonly scene: Scene;
  readonly input: Input;
  readonly audio: AudioSystem;
  readonly rng = new Rng(Date.now() % 1_000_000);
  city!: City;
  world!: CollisionWorld;
  cityVis!: CityVisuals;
  env!: Environment;
  vehicleFactory!: VehicleMeshFactory;
  charFactory!: CharacterFactory;
  traffic!: TrafficSystem;
  peds!: PedestrianSystem;
  ambient!: AmbientLife;
  rig!: CameraRig;
  player!: Player;
  markers!: MarkerSystem;
  interactions = new InteractionSystem();
  effects!: Effects;
  hud!: Hud;
  minimap!: Minimap;
  menus!: Menus;
  dialog!: Dialog;
  missions!: MissionManager;
  dispatch!: Dispatch;
  saves = new SaveStore();
  progress: ProgressData | null = null;
  slot = 0;
  mode: Mode = "title";
  waypoint: Vec2 | null = null;
  route: Vec2[] | null = null;
  private routeTimer = 0;
  private cityMap!: HTMLCanvasElement;
  private bigMap!: HTMLElement;
  private bigMapCanvas!: HTMLCanvasElement;
  readonly serviceVehicles = new Map<Role, Vehicle>();
  private serviceInteractions = new Map<Vehicle, () => void>();
  readonly npcs: Character[] = [];
  /** Active fire simulation (owned by a fire mission). */
  fire: FireSim | null = null;
  hose: { x: number; y: number; z: number; length: number } | null = null;
  spraying = false;
  ladderAllowed = false;
  ladderMode = false;
  pursuitTarget: Vehicle | null = null;
  spikes: SpikeStrip[] = [];
  spikesLeft = 2;
  /** Mission hook called when the player bumps the pursuit target. */
  onPursuitBump: ((strength: number) => void) | null = null;
  /** Comfort meter hook (ambulance missions). */
  onPlayerImpact: ((strength: number) => void) | null = null;
  private storyMarker: Marker | null = null;
  private headlight!: SpotLight;
  private sirenLight!: PointLight;
  private spikeMat!: StandardMaterial;
  private autosaveTimer = 120;
  private titleT = 0;
  private dialogResume: Mode = "play";
  /** Per-section CPU timings of the game loop (shown with Settings → Show FPS). */
  readonly profiler = new Profiler();
  private readonly envFocus = new Vector3();
  private readonly camFocus = new Vector3();
  readonly resolution: DynamicResolution;

  private constructor(
    readonly engine: AbstractEngine,
    readonly canvas: HTMLCanvasElement,
    public settings: Settings,
    readonly rendererName: string,
  ) {
    this.scene = new Scene(engine);
    this.scene.skipPointerMovePicking = true;
    this.input = new Input(canvas, settings);
    this.audio = new AudioSystem(settings);
    this.resolution = new DynamicResolution(engine, settings.quality);
    this.resolution.setEnabled(settings.dynamicResolution);
  }

  static async create(engine: AbstractEngine, canvas: HTMLCanvasElement, settings: Settings, rendererName: string, progress: (p: number, text: string) => void) {
    const g = new Game(engine, canvas, settings, rendererName);
    await g.build(progress);
    return g;
  }

  private async build(progress: (p: number, text: string) => void) {
    const step = async (p: number, text: string) => {
      progress(p, text);
      await new Promise((r) => setTimeout(r, 0));
    };
    await step(0.05, "Planning the streets…");
    this.city = generateCity(2026);
    this.world = new CollisionWorld(this.city.colliders, this.city.circles);
    const ui = document.getElementById("ui")!;
    this.hud = new Hud(ui, this.settings);
    this.dialog = new Dialog(ui);
    this.menus = new Menus(ui, this);
    this.buildBigMap(ui);

    await step(0.15, "Raising buildings…");
    this.rig = new CameraRig(this.scene, this.world);
    this.env = new Environment(this.scene, this.rig.camera, this.settings.quality);
    this.env.onThunder = () => this.audio.play("thunder");
    this.cityVis = buildCity(this.scene, this.city);
    this.env.addCasters(this.cityVis.shadowCasters);
    this.env.addReceivers(this.cityVis.receivers);

    await step(0.55, "Washing the fire trucks…");
    ShadowHooks.add = (m) => this.env.addCasters([m]);
    ShadowHooks.remove = (m) => this.env.removeCaster(m);
    this.vehicleFactory = new VehicleMeshFactory(this.scene);
    this.charFactory = new CharacterFactory(this.scene);
    this.effects = new Effects(this.scene);
    this.markers = new MarkerSystem(this.scene);
    this.traffic = new TrafficSystem(this.scene, this.vehicleFactory, this.city);
    this.peds = new PedestrianSystem(this.scene, this.charFactory, this.city, this.world);
    this.peds.onNearMiss = () => {
      if (this.rng.chance(0.3)) this.toast("Careful! Watch out for people.", "warn");
    };
    this.ambient = new AmbientLife(this.scene, this.city, this.world, this.traffic, this.peds);
    this.events.on("missionEnd", (e) => e.success && this.peds.cheer(this.player.x, this.player.z));
    this.applyDensity();

    await step(0.75, "Hiring heroes…");
    this.player = new Player(this.scene, this.charFactory, this.world);
    const st = stationFor(this.city, "police");
    this.player.teleport(st.entrance.x, st.entrance.z - 3, Math.PI);
    for (const role of ["police", "fire", "medic"] as Role[]) this.spawnServiceVehicle(role);
    this.missions = new MissionManager(this);
    this.missions.onSuccess = (def) => {
      if (def.story && this.progress && STORY[this.progress.story]?.id === def.id) {
        this.progress.story++;
        this.updateStoryMarker();
        if (this.progress.story >= STORY.length) this.toast("🏆 You finished the story! Keep answering calls to become a Rescue Legend.", "good", 6000);
        else this.toast(`★ New story mission at the ${stationFor(this.city, STORY[this.progress.story].role).name}!`, "good", 5000);
      }
    };
    this.dispatch = new Dispatch(this, CALL_GENERATORS);

    this.headlight = new SpotLight("headlight", Vector3.Zero(), new Vector3(0, -0.15, 1), Math.PI / 3, 6, this.scene);
    this.headlight.diffuse = Color3.FromHexString("#fff2d0");
    this.headlight.range = 60;
    this.headlight.intensity = 0;
    this.sirenLight = new PointLight("siren-light", Vector3.Zero(), this.scene);
    this.sirenLight.range = 25;
    this.sirenLight.intensity = 0;
    this.spikeMat = new StandardMaterial("spike-mat", this.scene);
    this.spikeMat.diffuseColor = Color3.FromHexString("#30343a");
    this.spikeMat.emissiveColor = Color3.FromHexString("#5a4a10");

    this.registerStations();

    // Allow sun + sky + headlight + siren + fire light on every material.
    const raiseLights = (m: unknown) => {
      if (m && typeof m === "object" && "maxSimultaneousLights" in m) (m as { maxSimultaneousLights: number }).maxSimultaneousLights = 6;
    };
    this.scene.materials.forEach(raiseLights);
    this.scene.onNewMaterialAddedObservable.add(raiseLights);

    await step(0.9, "Drawing the map…");
    this.cityMap = renderCityMap(this.city);
    this.minimap = new Minimap(this.hud.minimapCanvas, this.cityMap, this.city);

    // Start rendering, then wait (bounded) for shaders to compile.
    this.rig.snap(0, -200, 0);
    this.installRobustnessHooks();
    this.engine.runRenderLoop(() => this.frame());
    await Promise.race([this.scene.whenReadyAsync(), new Promise((r) => setTimeout(r, 15000))]);
    await step(1, TIPS[Math.floor(Math.random() * TIPS.length)]);
  }

  /** Resize, tab visibility, GPU context loss and audio-unlock handling. */
  private installRobustnessHooks() {
    const onResize = () => {
      this.resolution.apply();
      this.engine.resize();
    };
    window.addEventListener("resize", onResize);
    window.visualViewport?.addEventListener("resize", onResize);

    document.addEventListener("visibilitychange", () => {
      if (document.hidden) {
        // Pause the world so nobody crashes/catches fire while the player is away.
        if (this.mode === "play") this.pauseGame();
        this.audio.suspend();
      } else {
        this.profiler.resetInterval();
        this.audio.resume();
      }
    });

    // Browsers may start/keep the AudioContext suspended until a user gesture.
    const unlock = () => {
      if (!document.hidden) this.audio.resume();
    };
    window.addEventListener("pointerdown", unlock, true);
    window.addEventListener("keydown", unlock, true);

    this.engine.onContextLostObservable.add(() => {
      if (this.mode === "play") this.pauseGame();
      this.toast("⚠️ The graphics card took a break – restoring the picture…", "warn", 6000);
    });
    this.engine.onContextRestoredObservable.add(() => {
      this.resolution.apply();
      this.engine.resize();
      this.toast("✅ Graphics restored", "good", 2500);
    });
  }

  /** Opens the pause menu (same as pressing Esc during play). */
  pauseGame() {
    if (this.mode !== "play") return;
    this.mode = "pause";
    this.input.releasePointer();
    this.menus.showPause();
  }

  // ---------------------------------------------------------------- setup helpers
  private applyDensity() {
    const [cars, peds, parked] = QUALITY_DENSITY[this.settings.quality];
    this.traffic.maxCars = cars;
    this.traffic.maxParked = parked;
    this.peds.maxPeds = peds;
  }

  private buildBigMap(ui: HTMLElement) {
    this.bigMap = document.createElement("div");
    this.bigMap.id = "bigmap";
    this.bigMap.className = "hidden";
    this.bigMapCanvas = document.createElement("canvas");
    this.bigMapCanvas.width = 1100;
    this.bigMapCanvas.height = 1100;
    this.bigMap.appendChild(this.bigMapCanvas);
    const legend = document.createElement("div");
    legend.className = "legend panel";
    legend.innerHTML = "Click: set GPS waypoint • Right click: clear • M / Esc: close";
    this.bigMap.appendChild(legend);
    ui.appendChild(this.bigMap);
    const toWorld = (e: MouseEvent) => {
      const r = this.bigMapCanvas.getBoundingClientRect();
      const k = this.bigMapCanvas.width / Math.max(this.cityMap.width, this.cityMap.height);
      const mx = ((e.clientX - r.left) / r.width) * this.bigMapCanvas.width;
      const my = ((e.clientY - r.top) / r.height) * this.bigMapCanvas.height;
      return fromMap(mx / k, my / k);
    };
    this.bigMapCanvas.addEventListener("mousedown", (e) => {
      if (e.button === 0) {
        this.waypoint = toWorld(e);
        this.audio.play("click");
        this.toast("📍 GPS waypoint set", "info", 1500);
      } else {
        this.waypoint = null;
      }
      this.routeTimer = 0;
      this.drawBigMap();
    });
    this.bigMapCanvas.addEventListener("contextmenu", (e) => e.preventDefault());
  }

  private registerStations() {
    for (const st of this.city.stations) {
      this.interactions.add({
        x: st.entrance.x,
        z: st.entrance.z,
        radius: 4,
        label: `Enter ${st.name}`,
        priority: 1,
        onUse: () => this.openStation(st.role),
      });
    }
  }

  spawnServiceVehicle(role: Role, spot?: { x: number; z: number; heading: number }): Vehicle {
    const old = this.serviceVehicles.get(role);
    if (old && old !== this.player?.vehicle) this.removeVehicle(old);
    const st = stationFor(this.city, role);
    const at = spot ?? st.vehicle;
    const v = new Vehicle(this.scene, this.vehicleFactory, SERVICE_MODEL[role], at.x, at.z, at.heading, "#ffffff", role);
    v.persistent = true;
    v.driver = "none";
    v.controls = { throttle: 0, brake: 1, steer: 0, handbrake: true };
    this.traffic.vehicles.push(v);
    this.serviceVehicles.set(role, v);
    this.applyUpgrades(v);
    const remove = this.interactions.add({
      x: v.x,
      z: v.z,
      radius: VEHICLE_SPECS[v.model].length / 2 + 2,
      label: `Get in the ${v.model === "fire" ? "fire truck" : v.model === "police" ? "police car" : "ambulance"}`,
      follow: () => ({ x: v.x, z: v.z }),
      enabled: () => !v.disposed && this.player.onFoot && !this.hose,
      onUse: () => this.enterVehicle(v),
    });
    this.serviceInteractions.set(v, remove);
    return v;
  }

  /** Applies unlock upgrades (speed, livery) to a service vehicle. */
  applyUpgrades(v: Vehicle) {
    if (!v.role || !this.progress) return;
    const base = VEHICLE_SPECS[v.model];
    const fast = (v.role === "police" && hasUnlock(this.progress, "police_interceptor")) ||
      (v.role === "fire" && hasUnlock(this.progress, "fire_engine")) ||
      (v.role === "medic" && hasUnlock(this.progress, "medic_engine"));
    v.body.spec.maxSpeed = base.maxSpeed * (fast ? 1.18 : 1);
    v.body.spec.accel = base.accel * (fast ? 1.2 : 1);
    v.setGold(hasUnlock(this.progress, "livery_gold"));
  }

  removeVehicle(v: Vehicle) {
    this.serviceInteractions.get(v)?.();
    this.serviceInteractions.delete(v);
    for (const [r, sv] of this.serviceVehicles) if (sv === v) this.serviceVehicles.delete(r);
    this.traffic.remove(v);
  }

  get allVehicles(): Vehicle[] {
    return this.traffic.vehicles;
  }

  // ---------------------------------------------------------------- MenuHost
  listSaves() {
    return this.saves.list();
  }

  deleteSave(slot: number) {
    return this.saves.remove(slot);
  }

  uiSound(name: "click" | "open" | "close") {
    this.audio.init();
    this.audio.play(name);
  }

  captureKey(cb: (code: string) => void) {
    this.input.captureNext(cb);
  }

  applySettings(s: Settings, rendererChanged: boolean) {
    const qualityChanged = s.quality !== this.settings.quality;
    this.settings = s;
    saveSettings(s);
    this.input.setSettings(s);
    this.hud.setSettings(s);
    this.audio.applyVolumes(s);
    if (qualityChanged) {
      this.env.applyQuality(s.quality);
      this.applyDensity();
      this.resolution.setQuality(s.quality);
    }
    if (s.dynamicResolution !== this.resolution.enabled) this.resolution.setEnabled(s.dynamicResolution);
    if (rendererChanged && confirm("The renderer change needs a page reload. Reload now? (Your game is saved first.)")) {
      void this.autosave().then(() => location.reload());
    }
  }

  async startGame(slot: number, fresh: boolean) {
    this.audio.init();
    this.slot = slot;
    let data: SaveSlot | null = null;
    if (!fresh) data = await this.saves.load(slot);
    this.progress = data?.data ?? newProgress();
    this.menus.close();
    this.env.timeOfDay = this.progress.timeOfDay;
    this.missions.abort();
    this.dispatch.reset();
    for (const v of [...this.traffic.vehicles]) if (!v.role) this.traffic.remove(v);
    this.player.vehicle = null;
    this.player.character.setVisible(true);
    for (const role of ["police", "fire", "medic"] as Role[]) this.spawnServiceVehicle(role);
    const role = this.progress.lastRole;
    this.player.setRole(role);
    const st = stationFor(this.city, role);
    this.player.teleport(st.entrance.x, st.entrance.z - 3, Math.PI);
    this.rig.snap(this.player.x, this.player.z, Math.PI);
    this.rig.yaw = Math.PI;
    this.updateStoryMarker();
    this.mode = "play";
    this.hud.show(true);
    this.canvas.focus();
    if (fresh) {
      await this.saves.save(slot, this.progress);
      this.say(
        "Chief Rivera",
        `Welcome to Rescue City, Cadet! Today you'll be a <b>police officer</b>, a <b>firefighter</b> and a <b>paramedic</b>. Your first story mission is waiting at the <b>Police Station</b> – walk to the ★ marker right behind you and press <span class="key">${this.hud.key("interact")}</span>.`,
        [{ label: "Let's go! 🚀", value: 0 }],
      );
    } else {
      this.toast(`Welcome back, ${RANKS[rankIndex(totalXp(this.progress))].title}!`, "good");
    }
  }

  resume() {
    this.menus.close();
    this.mode = "play";
    this.canvas.focus();
  }

  async saveNow() {
    await this.autosave();
    this.toast("💾 Game saved", "good", 2000);
  }

  async autosave() {
    if (!this.progress) return;
    this.progress.timeOfDay = this.env.timeOfDay;
    this.progress.lastRole = this.player.role;
    await this.saves.save(this.slot, this.progress);
  }

  async quitToTitle() {
    await this.autosave();
    this.missions.abort();
    this.dispatch.reset();
    this.hud.show(false);
    this.hud.dispatch(null);
    this.mode = "title";
    this.progress = null;
    this.menus.showTitle();
  }

  // ---------------------------------------------------------------- helpers for missions
  toast(text: string, kind: ToastKind = "info", ms = 3500) {
    this.hud.toast(text, kind, ms);
  }

  /** Shows a dialog; the world is paused while it is open. */
  say<T>(speaker: string, text: string, choices?: DialogChoice<T>[]): Promise<T> {
    if (this.mode !== "dialog") this.dialogResume = this.mode === "title" ? "play" : this.mode;
    this.mode = "dialog";
    this.input.releasePointer();
    this.audio.play("open");
    return this.dialog.show(speaker, text, choices).then((v) => {
      if (!this.dialog.isOpen && this.mode === "dialog") this.mode = this.dialogResume;
      return v;
    });
  }

  spawnNpc(look: Look, x: number, z: number, heading = 0, pose: Pose = "auto"): Character {
    const c = new Character(this.scene, this.charFactory, look);
    c.x = x;
    c.z = z;
    c.y = 0.16;
    c.heading = heading;
    c.pose = pose;
    this.npcs.push(c);
    c.sync(0);
    return c;
  }

  removeNpc(c: Character | null | undefined) {
    if (!c) return;
    const i = this.npcs.indexOf(c);
    if (i >= 0) this.npcs.splice(i, 1);
    c.dispose();
  }

  nearestServiceVehicle(role: Role): Vehicle {
    const v = this.serviceVehicles.get(role);
    if (v && !v.disposed) return v;
    return this.spawnServiceVehicle(role);
  }

  enterVehicle(v: Vehicle) {
    if (v.disposed || !this.player.onFoot) return;
    this.player.enter(v);
    this.audio.play("door");
    if (v.role) {
      this.toast(`${ROLE_INFO[v.role].icon} You are now on duty as a ${ROLE_INFO[v.role].title}!`, "info", 2500);
      if (this.progress) this.progress.lastRole = v.role;
    }
  }

  awardXp(role: Role, amount: number, reason: string) {
    if (!this.progress || amount <= 0) return;
    const res = addXp(this.progress, role, amount);
    this.events.emit("xp", { role, amount, reason });
    this.toast(`+${amount} XP – ${reason}`, "good", 3000);
    this.audio.play("xp");
    if (res.levelUp) this.toast(`${ROLE_INFO[role].icon} ${ROLE_INFO[role].name} level ${res.levelUp.level}!`, "good", 4000);
    if (res.rankUp) {
      setTimeout(() => {
        this.hud.banner("RANK UP!", `★ You are now a ${res.rankUp!.title}`);
        this.audio.play("rank");
      }, 2600);
    }
    for (const u of res.unlocked) {
      this.toast(`🔓 Unlocked: ${u.name} – ${u.description}`, "good", 6000);
      for (const v of this.serviceVehicles.values()) this.applyUpgrades(v);
    }
  }

  get spikeCapacity() {
    return this.progress && hasUnlock(this.progress, "police_spikes") ? 4 : 2;
  }

  /** Places a spike strip on the road ahead of the pursuit target. */
  deploySpikes() {
    const t = this.pursuitTarget;
    if (!t || t.disposed || this.spikesLeft <= 0) return;
    const ai = t.ai as AiState;
    // Put it ~35 m ahead along the suspect's path.
    let target = { x: t.x + t.body.forwardX * 35, z: t.z + t.body.forwardZ * 35 };
    let acc = 0;
    let px = t.x;
    let pz = t.z;
    for (let i = ai.pathIndex + 1; i < ai.path.length; i++) {
      const p = ai.path[i];
      acc += Math.hypot(p.x - px, p.z - pz);
      px = p.x;
      pz = p.z;
      if (acc > 35) {
        target = p;
        break;
      }
    }
    const heading = t.heading;
    const mesh = MeshBuilder.CreateBox("spikes", { width: 6.5, height: 0.12, depth: 0.7 }, this.scene);
    mesh.position.set(target.x, 0.06, target.z);
    mesh.rotation.y = heading;
    mesh.material = this.spikeMat;
    this.spikes.push({ x: target.x, z: target.z, heading, mesh, life: 25 });
    this.spikesLeft--;
    this.audio.play("spikes");
    this.toast(`📍 Spike strip placed ahead of the suspect! (${this.spikesLeft} left)`, "info", 2500);
  }

  clearSpikes() {
    for (const s of this.spikes) s.mesh.dispose();
    this.spikes = [];
  }

  private updateStoryMarker() {
    this.markers.remove(this.storyMarker);
    this.storyMarker = null;
    if (!this.progress) return;
    const next = STORY[this.progress.story];
    if (!next) return;
    const st = stationFor(this.city, next.role);
    this.storyMarker = this.markers.add({ x: st.entrance.x, z: st.entrance.z, color: "#ffc531", icon: "★", radius: 2, gps: false });
  }

  openStation(role: Role) {
    const st = stationFor(this.city, role);
    const prev = this.mode;
    this.mode = "pause";
    this.input.releasePointer();
    this.audio.play("open");
    const close = () => {
      this.menus.close();
      this.mode = prev === "pause" ? "play" : prev;
      this.canvas.focus();
    };
    const story = this.progress ? STORY[this.progress.story] : undefined;
    const vehicleName = role === "fire" ? "fire truck" : role === "police" ? "police car" : "ambulance";
    const options = [
      {
        label: `${ROLE_INFO[role].icon} Go on duty as ${ROLE_INFO[role].title}`,
        desc: "Change into this uniform",
        action: () => {
          this.player.setRole(role);
          if (this.progress) this.progress.lastRole = role;
          close();
          this.toast(`${ROLE_INFO[role].icon} You are now a ${ROLE_INFO[role].title}!`, "good");
        },
      },
      {
        label: `🔧 Get a fresh ${vehicleName}`,
        desc: "Your vehicle will be waiting outside",
        disabled: this.missions.active,
        action: () => {
          this.spawnServiceVehicle(role);
          close();
        },
      },
    ];
    if (story && story.role === role) {
      options.unshift({
        label: `★ Story: ${story.title}`,
        desc: story.description,
        disabled: this.missions.active,
        action: () => {
          close();
          this.missions.start(() => story.create(this));
        },
      });
    }
    options.push({ label: "💾 Save game", desc: "Save your progress", disabled: false, action: () => void this.saveNow().then(close) });
    this.menus.showStation(st.name, role, options, close);
  }

  // ---------------------------------------------------------------- frame
  private frame() {
    const prof = this.profiler;
    prof.begin();
    const dt = Math.min(0.05, this.engine.getDeltaTime() / 1000 || 0.016);
    this.input.update();
    this.handleGlobalInput();
    prof.lap("input");

    if (this.mode === "title") {
      this.titleT += dt;
      const a = this.titleT * 0.04;
      this.rig.camera.position.set(Math.sin(a) * 420, 170, Math.cos(a) * 420);
      this.rig.camera.setTarget(TITLE_TARGET);
      this.env.update(dt * 4, ORIGIN);
      this.cityVis.update(dt);
      this.cityVis.setNight(this.env.nightFactor);
      this.syncSignals();
      prof.lap("world");
    } else if (this.mode === "play") {
      this.update(dt);
    } else {
      // Paused / map / dialog: keep visuals alive but freeze the simulation.
      this.audio.update(dt, { inVehicle: false, speedRatio: 0, throttle: 0, siren: null, horn: false, water: false, fireLevel: 0, rain: 0, paused: true });
      this.effects.setWater(false);
      if (this.mode === "dialog") this.updateCamera(0.016);
      prof.lap("paused");
    }
    const drawCalls = (this.engine as unknown as { _drawCalls?: { fetchNewFrame(): void; current: number } })._drawCalls;
    drawCalls?.fetchNewFrame();
    this.scene.render();
    prof.lap("render");
    if (drawCalls) prof.count("draws", drawCalls.current);
    this.input.endFrame();
    if (prof.end()) this.onProfilerWindow();
  }

  private handleGlobalInput() {
    if (this.input.pauseRequested) {
      this.input.pauseRequested = false;
      if (this.mode === "map") this.closeMap();
      else if (this.menus.isOpen) this.menus.back();
      else if (this.mode === "play") {
        this.mode = "pause";
        this.input.releasePointer();
        this.menus.showPause();
      }
    }
    // Gamepad navigation in menus and dialogs.
    if (this.menus.isOpen) {
      if (this.input.padPressed(13)) this.menus.moveFocus(1);
      if (this.input.padPressed(12)) this.menus.moveFocus(-1);
      if (this.input.padPressed(0)) this.menus.activateFocused();
      if (this.input.padPressed(1)) this.menus.back();
    } else if (this.dialog.isOpen) {
      if (this.input.padPressed(13)) this.dialog.move(1);
      if (this.input.padPressed(12)) this.dialog.move(-1);
      if (this.input.padPressed(0)) this.dialog.confirmFocused();
    } else if (this.mode === "map") {
      if (this.input.pressed("map") || this.input.padPressed(1)) this.closeMap();
    } else if (this.mode === "play" && this.input.pressed("map")) {
      this.mode = "map";
      this.input.releasePointer();
      this.bigMap.classList.remove("hidden");
      this.drawBigMap();
    }
  }

  private closeMap() {
    this.bigMap.classList.add("hidden");
    this.mode = "play";
    this.canvas.focus();
  }

  private drawBigMap() {
    drawBigMap(this.bigMapCanvas, this.cityMap, this.city, {
      x: this.player.x,
      z: this.player.z,
      heading: this.player.heading,
      camYaw: this.rig.yaw,
      markers: this.markers.markers,
      route: this.route,
      waypoint: this.waypoint,
    });
  }

  private syncSignals() {
    this.cityVis.setSignals(this.traffic.signals.state("ns"), this.traffic.signals.state("ew"));
  }

  private update(dt: number) {
    const p = this.player;
    const input = this.input;
    if (this.progress) this.progress.playTime += dt;

    // ---- Player control
    const v = p.vehicle;
    if (v) {
      if (this.ladderMode) {
        v.controls = { throttle: 0, brake: 1, steer: 0, handbrake: true };
        const m = input.move;
        v.ladderYaw += m.x * dt * 0.9;
        v.ladderPitch = Math.max(0, Math.min(1.25, v.ladderPitch + m.y * dt * 0.5));
        if (input.isDown("sprint")) v.ladderExtend = Math.min(1, v.ladderExtend + dt * 0.35);
        if (input.isDown("handbrake")) v.ladderExtend = Math.max(0, v.ladderExtend - dt * 0.5);
        if (input.pressed("use")) this.ladderMode = false;
      } else {
        p.updateVehicle(input);
        // Stow the ladder when driving.
        v.ladderExtend = Math.max(0, v.ladderExtend - dt * 0.6);
        v.ladderPitch = Math.max(0, v.ladderPitch - dt * 0.6);
        v.ladderYaw *= Math.exp(-dt * 2);
        if (this.ladderAllowed && v.model === "fire" && Math.abs(v.body.speed) < 1 && input.pressed("use")) {
          this.ladderMode = true;
          this.toast("🪜 Ladder: A/D turn • W/S raise • Shift extend • Space retract • F done", "info", 6000);
        }
        if (v.model === "police" && input.pressed("spikes")) {
          if (this.pursuitTarget) this.deploySpikes();
          else this.toast("Spike strips are only used during a pursuit.", "info", 2000);
        }
        if (input.pressed("interact")) {
          const inter = this.interactions.find(p.x, p.z, true);
          if (inter) inter.onUse();
          else if (Math.abs(v.body.speed) < 4) {
            if (p.exit()) this.audio.play("door");
          }
        }
      }
    } else {
      this.ladderMode = false;
      p.aiming = !!this.hose && input.isDown("use");
      p.updateFoot(dt, input, this.rig.forward, this.allVehicles);
      if (input.pressed("interact")) {
        const inter = this.interactions.find(p.x, p.z, false);
        if (inter) inter.onUse();
      }
    }

    // ---- AI
    const prof = this.profiler;
    prof.lap("player");
    this.traffic.update(dt, {
      player: { x: p.x, z: p.z, vehicle: p.vehicle, heading: p.heading },
      cameraForward: this.rig.forward,
    }, this.allVehicles);
    this.syncSignals();
    prof.lap("traffic");

    // ---- Physics (fixed sub-steps)
    const steps = Math.max(1, Math.ceil(dt / (1 / 60)));
    const h = dt / steps;
    const vehicles = this.allVehicles;
    let playerImpact = 0;
    for (let s = 0; s < steps; s++) {
      for (const veh of vehicles) {
        veh.body.step(h, veh.controls);
        veh.body.resolveStatic(this.world);
        if (veh === p.vehicle) playerImpact = Math.max(playerImpact, veh.body.impact);
      }
      for (let i = 0; i < vehicles.length; i++) {
        for (let j = i + 1; j < vehicles.length; j++) {
          const a = vehicles[i];
          const b = vehicles[j];
          const imp = resolveCarPair(a.body, b.body);
          if (imp > 0) {
            if (a === p.vehicle || b === p.vehicle) playerImpact = Math.max(playerImpact, imp);
            const other = a === p.vehicle ? b : b === p.vehicle ? a : null;
            if (other && other === this.pursuitTarget && imp > 2.5) this.onPursuitBump?.(imp);
          }
        }
      }
    }
    for (const veh of vehicles) {
      if (veh.body.impact > 3.5) {
        const near = dist2(veh.x, veh.z, p.x, p.z) < 60 * 60;
        if (near) {
          this.effects.burstSparks(veh.body.impactX, 0.7, veh.body.impactZ, veh.body.impact * 4);
          if (veh === p.vehicle || dist2(veh.x, veh.z, p.x, p.z) < 30 * 30) this.audio.play("impact", veh.body.impact);
        }
      }
      veh.sync(dt);
    }
    if (playerImpact > 2) this.onPlayerImpact?.(playerImpact);
    prof.lap("physics");

    // ---- Spikes
    for (const s of [...this.spikes]) {
      s.life -= dt;
      const t = this.pursuitTarget;
      if (t && !t.disposed && dist2(t.x, t.z, s.x, s.z) < 3.4 * 3.4) {
        t.body.tireHealth = 0.12;
        this.audio.play("pop");
        this.effects.burstSparks(t.x, 0.4, t.z, 60);
        this.toast("💥 The suspect's tyres are flat!", "good");
        this.onPursuitBump?.(12);
        s.life = 0;
      }
      if (s.life <= 0) {
        s.mesh.dispose();
        this.spikes.splice(this.spikes.indexOf(s), 1);
      }
    }

    // ---- Pedestrians and NPCs
    this.peds.update(dt, p.x, p.z, vehicles, p.vehicle);
    this.ambient.update(dt, p.x, p.z, p.vehicle, this.rig.forward);
    for (const n of this.npcs) {
      // Mission NPCs are never run over either.
      for (const veh of vehicles) {
        for (const c of veh.body.circleCenters()) {
          const ex = n.x - c.x;
          const ez = n.z - c.z;
          const rr = c.r + 0.45;
          const e2 = ex * ex + ez * ez;
          if (e2 < rr * rr && n.pose !== "lie" && n.visible) {
            const e = Math.sqrt(e2) || 1;
            n.x += (ex / e) * (rr - e);
            n.z += (ez / e) * (rr - e);
          }
        }
      }
      n.sync(dt);
    }
    prof.lap("peds");

    // ---- Hose & fire
    this.spraying = false;
    if (this.hose && p.onFoot) {
      p.leash = { x: this.hose.x, z: this.hose.z, length: this.hose.length };
      const ch = p.character;
      const hand = new Vector3(ch.x + Math.sin(ch.heading) * 0.55, ch.y + 1.25, ch.z + Math.cos(ch.heading) * 0.55);
      this.effects.setHose(new Vector3(this.hose.x, this.hose.y, this.hose.z), hand);
      if (p.aiming) {
        const dir = this.rig.camera.getDirection(Vector3.Forward());
        const big = this.progress ? hasUnlock(this.progress, "fire_tank") : false;
        const aim = new Vector3(dir.x, Math.max(-0.2, dir.y + 0.18), dir.z).normalize();
        this.effects.setWater(true, hand.x, hand.y, hand.z, aim.x, aim.y, aim.z, big ? 1.25 : 1);
        this.fire?.spray(hand.x, hand.y, hand.z, aim.x, aim.y, aim.z, big ? 28 : 22, big ? 1.6 : 1.2, dt);
        this.spraying = true;
      } else this.effects.setWater(false);
    } else {
      p.leash = null;
      this.effects.setHose(null);
      this.effects.setWater(false);
    }
    this.effects.sim = this.fire;
    this.effects.update(dt);
    prof.lap("fx");

    // ---- Missions & dispatch
    this.missions.update(dt);
    this.dispatch.update(dt);
    this.markers.update(dt, { x: this.rig.camera.position.x, z: this.rig.camera.position.z });
    prof.lap("missions");

    // ---- World visuals
    this.envFocus.set(p.x, 0, p.z);
    this.env.update(dt, this.envFocus);
    this.cityVis.update(dt);
    this.cityVis.setNight(this.env.nightFactor);
    this.updateVehicleLights(dt);
    prof.lap("world");
    this.updateCamera(dt);
    prof.lap("camera");
    this.updateHud(dt);
    prof.lap("hud");
    this.updateAudio(dt);
    prof.lap("audio");

    this.autosaveTimer -= dt;
    if (this.autosaveTimer <= 0) {
      this.autosaveTimer = 120;
      void this.autosave();
    }
  }

  private updateVehicleLights(dt: number) {
    const v = this.player.vehicle;
    if (v) {
      const fx = v.body.forwardX;
      const fz = v.body.forwardZ;
      this.headlight.position.set(v.x + fx * (v.body.spec.length / 2), 1.0, v.z + fz * (v.body.spec.length / 2));
      this.headlight.direction.set(fx, -0.12, fz);
      this.headlight.intensity = this.env.nightFactor > 0.25 || this.env.rainIntensity > 0.5 ? 2.2 : 0;
      if (v.sirenOn) {
        const t = performance.now() / 1000;
        const red = Math.floor(t * 5) % 2 === 0;
        this.sirenLight.diffuse.copyFrom(red ? SIREN_RED : SIREN_BLUE);
        this.sirenLight.position.set(v.x, v.body.spec.height + 1.2, v.z);
        this.sirenLight.intensity = 0.6 + this.env.nightFactor * 1.4;
      } else this.sirenLight.intensity = 0;
    } else {
      this.headlight.intensity = 0;
      this.sirenLight.intensity = 0;
    }
    void dt;
  }

  private updateCamera(dt: number) {
    const p = this.player;
    const v = p.vehicle;
    const look = this.mode === "play" ? this.input.look(dt) : { x: 0, y: 0 };
    this.rig.behind = !!v && this.input.isDown("camera");
    const f = this.camFocus;
    if (v && this.ladderMode) {
      const tip = v.ladderTip();
      this.rig.update(dt, "ladder", look, this.input.hasLookInput, f.set((tip.x + v.x) / 2, tip.y * 0.5, (tip.z + v.z) / 2), v.heading, 0, 8);
    } else if (v) {
      this.rig.update(dt, "vehicle", look, this.input.hasLookInput, f.set(v.x, 0, v.z), v.heading, v.body.speed, v.body.spec.length);
    } else {
      const ch = p.character;
      this.rig.update(dt, "foot", look, this.input.hasLookInput, f.set(ch.x, ch.y - 0.16, ch.z), ch.heading, 0, 1);
    }
  }

  private updateHud(dt: number) {
    const p = this.player;
    const prog = this.progress!;
    const xp = totalXp(prog);
    const r = rankIndex(xp);
    const next = RANKS[r + 1];
    const frac = next ? (xp - RANKS[r].xp) / (next.xp - RANKS[r].xp) : 1;
    this.hud.setRole(p.role, RANKS[r].title, frac, { police: roleLevel(prog.xp.police), fire: roleLevel(prog.xp.fire), medic: roleLevel(prog.xp.medic) });

    const obj = this.missions.objective;
    const extra = this.missionHud;
    if (obj) this.hud.setObjective(obj.title, obj.text, extra?.text ?? "", obj.timer, extra?.meter ?? null);
    else if (this.missions.retryAvailable) this.hud.setObjective("Mission failed", `Press <span class="key">${this.hud.key("retry")}</span> to try again`);
    else if (this.waypoint) this.hud.setObjective("Free roam", "Follow the GPS to your waypoint 📍", "Answer 📻 dispatch calls to earn XP");
    else this.hud.setObjective(null);

    const v = p.vehicle;
    const tools: string[] = [];
    let radar: string | null = null;
    if (v) {
      if (v.model === "police" && this.pursuitTarget) tools.push(`📍 Spikes ×${this.spikesLeft} [${this.hud.key("spikes")}]`);
      if (v.model === "fire" && this.ladderAllowed) tools.push(this.ladderMode ? "🪜 Ladder active" : `🪜 Ladder [${this.hud.key("use")}]`);
      if (v.model === "police") radar = this.radarReading(v);
    } else if (this.hose) tools.push(`💧 Hose [${this.hud.key("use")}] hold to spray`);
    this.hud.setVehicle(v ? v.speedKmh : null, !!v?.sirenOn, tools, radar);

    // Interaction prompt
    let prompt: string | null = null;
    let promptAction: "interact" | "use" = "interact";
    if (v) {
      const inter = this.interactions.find(p.x, p.z, true);
      if (inter) prompt = inter.label;
      else if (this.ladderAllowed && v.model === "fire" && !this.ladderMode && Math.abs(v.body.speed) < 1) {
        prompt = "Use the ladder";
        promptAction = "use";
      } else if (Math.abs(v.body.speed) < 1.5 && !this.ladderMode) prompt = "Get out";
    } else {
      const inter = this.interactions.find(p.x, p.z, false);
      if (inter) prompt = inter.label;
    }
    this.hud.prompt(prompt, promptAction);

    // GPS route
    this.routeTimer -= dt;
    if (this.routeTimer <= 0) {
      this.routeTimer = 0.5;
      const target = this.markers.gpsTarget ?? (this.waypoint ? { x: this.waypoint.x, z: this.waypoint.z } : null);
      if (this.waypoint && dist(p.x, p.z, this.waypoint.x, this.waypoint.z) < 15) {
        this.waypoint = null;
        this.toast("📍 You reached your waypoint", "info", 1500);
      }
      this.route = target && dist(p.x, p.z, target.x, target.z) > 25 ? routeBetween(this.city.nodes, { x: p.x, z: p.z }, { x: target.x, z: target.z }) : null;
    }
    this.minimap.draw({
      x: p.x,
      z: p.z,
      heading: p.heading,
      camYaw: this.rig.yaw,
      markers: this.markers.markers,
      route: this.route,
      waypoint: this.waypoint,
    });
    this.hud.setClock(this.env.timeOfDay, this.env.rainIntensity > 0.4);
  }

  /** Called once per profiler window (~1 s): adaptive resolution + FPS/profiler overlay. */
  private onProfilerWindow() {
    const pr = this.profiler;
    this.resolution.sample(pr.frameMs, pr.intervalMs, this.mode === "play" || this.mode === "title");
    if (!this.settings.showFps) {
      this.hud.setFps(null);
      return;
    }
    const draws = Math.round(pr.extra.draws ?? 0);
    const people = this.peds.peds.length + this.npcs.length;
    this.hud.setFps(
      this.engine.getFps(),
      `${this.rendererName} • ${this.settings.quality}${this.settings.autoQuality ? " (auto)" : ""} • ${Math.round(this.resolution.scale * 100)}% res • ${draws} draws • ${this.scene.getActiveMeshes().length} meshes • ${this.allVehicles.length} cars • ${people} people`,
      `CPU ${pr.frameMs.toFixed(1)} ms/frame: ${pr.summary()}`,
    );
  }

  /** Extra HUD line and meter supplied by the running mission. */
  missionHud: { text?: string; meter?: { value: number; color: string } } | null = null;

  private radarReading(v: Vehicle): string | null {
    let best: Vehicle | null = null;
    let bestD = 70;
    const fx = v.body.forwardX;
    const fz = v.body.forwardZ;
    for (const o of this.allVehicles) {
      if (o === v) continue;
      const dx = o.x - v.x;
      const dz = o.z - v.z;
      const ahead = dx * fx + dz * fz;
      if (ahead < 3 || ahead > bestD) continue;
      if (Math.abs(dx * fz - dz * fx) > 5) continue;
      best = o;
      bestD = ahead;
    }
    if (!best) return "📡 Radar: —";
    const kmh = Math.round(best.speedKmh);
    return `📡 Radar: ${kmh} km/h ${kmh > 55 ? "⚠ SPEEDING" : "✓"}`;
  }

  private updateAudio(dt: number) {
    const v = this.player.vehicle;
    let fireLevel = 0;
    if (this.fire) {
      const c = this.fire.cells.find((c) => c.intensity > 0.05);
      if (c) fireLevel = Math.max(0, 1 - dist(c.x, c.z, this.player.x, this.player.z) / 60) * Math.min(1, this.fire.totalIntensity() / 6);
    }
    this.audio.update(dt, {
      inVehicle: !!v,
      speedRatio: v ? Math.min(1, Math.abs(v.body.speed) / v.body.spec.maxSpeed) : 0,
      throttle: v ? this.input.throttle : 0,
      siren: v?.sirenOn ? v.role ?? null : null,
      horn: !!v && this.input.isDown("horn"),
      water: this.spraying,
      fireLevel,
      rain: this.env.rainIntensity,
      paused: false,
    });
  }

  showTitle() {
    this.mode = "title";
    this.hud.show(false);
    this.menus.showTitle();
  }

  /** QA helpers (used by the smoke test and handy from the console). */
  debugStartCall(role: Role, index: number) {
    const call = CALL_GENERATORS[role][index]?.(this, this.rng);
    if (call) this.missions.start(call.factory);
  }

  debugStartStory(index: number) {
    const st = STORY[index];
    if (st) this.missions.start(() => st.create(this));
  }
}
