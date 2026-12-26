import {
  CascadedShadowGenerator,
  Color3,
  Color4,
  ColorCurves,
  DefaultRenderingPipeline,
  DirectionalLight,
  GlowLayer,
  HemisphericLight,
  ImageProcessingConfiguration,
  Mesh,
  MeshBuilder,
  ParticleSystem,
  ReflectionProbe,
  RenderTargetTexture,
  SSAO2RenderingPipeline,
  Scene,
  ShadowGenerator,
  Vector3,
  type AbstractMesh,
  type Camera,
} from "@babylonjs/core";
import type { Quality } from "../core/settings";
import { clamp, lerp } from "../core/math";
import { softDotTexture } from "./textures";
import { SkyDome, type SkyState } from "./sky";
import { WorldQuality } from "./worldQuality";

const c3 = (h: string) => Color3.FromHexString(h);

/** Sky palette keyframes keyed by sun elevation (sine of the sun angle). */
interface SkyKey {
  e: number;
  zenith: Color3;
  horizon: Color3;
  glow: Color3;
  sun: Color3;
  light: Color3;
  cloudLit: Color3;
  cloudShade: Color3;
}
const KEYS: SkyKey[] = [
  { e: -0.3, zenith: c3("#040917"), horizon: c3("#132042"), glow: c3("#000000"), sun: c3("#000000"), light: c3("#9fb6ff"), cloudLit: c3("#2a3552"), cloudShade: c3("#10172a") },
  { e: -0.1, zenith: c3("#0e1f4a"), horizon: c3("#4a4a7c"), glow: c3("#7a3f5c"), sun: c3("#000000"), light: c3("#9fb6ff"), cloudLit: c3("#8a6a8e"), cloudShade: c3("#2c2f50") },
  { e: -0.02, zenith: c3("#1d3e7c"), horizon: c3("#e8936e"), glow: c3("#ff6a3a"), sun: c3("#ff9a50"), light: c3("#ff9a5a"), cloudLit: c3("#ffa27a"), cloudShade: c3("#6a5078") },
  { e: 0.06, zenith: c3("#2f62ad"), horizon: c3("#ffbd88"), glow: c3("#ff8a48"), sun: c3("#ffd8a0"), light: c3("#ffb87a"), cloudLit: c3("#ffd2a8"), cloudShade: c3("#93809a") },
  { e: 0.2, zenith: c3("#3a7ccf"), horizon: c3("#cfe2ee"), glow: c3("#c08a5a"), sun: c3("#fff1d6"), light: c3("#ffe6c4"), cloudLit: c3("#fff8ee"), cloudShade: c3("#aab4c6") },
  { e: 0.45, zenith: c3("#2b6fd0"), horizon: c3("#b4d8f4"), glow: c3("#4a4030"), sun: c3("#fffbea"), light: c3("#fff4e2"), cloudLit: c3("#ffffff"), cloudShade: c3("#b6c3d6") },
];
const STORM = { zenith: c3("#4f5864"), horizon: c3("#7b8590"), cloudLit: c3("#959ea9"), cloudShade: c3("#4a525c") };

function sampleKeys(e: number): SkyKey {
  if (e <= KEYS[0].e) return KEYS[0];
  for (let i = 1; i < KEYS.length; i++) {
    const b = KEYS[i];
    if (e <= b.e) {
      const a = KEYS[i - 1];
      const t = (e - a.e) / (b.e - a.e);
      const L = (k: keyof Omit<SkyKey, "e">) => Color3.Lerp(a[k], b[k], t);
      return { e, zenith: L("zenith"), horizon: L("horizon"), glow: L("glow"), sun: L("sun"), light: L("light"), cloudLit: L("cloudLit"), cloudShade: L("cloudShade") };
    }
  }
  return KEYS[KEYS.length - 1];
}

const PROBE_SIZE: Record<Quality, number> = { low: 64, medium: 128, high: 256, ultra: 256 };

/** Sky, lighting, shadows, post-processing, image-based reflections, day/night cycle and weather. */
export class Environment {
  readonly sun: DirectionalLight;
  readonly hemi: HemisphericLight;
  private sky: SkyDome;
  private probe: ReflectionProbe | null = null;
  private probeTime = -100;
  private probeRain = -1;
  private probeTimer = 0;
  private probeReadyChecks = 0;
  private shadowGen: ShadowGenerator | null = null;
  private pipeline: DefaultRenderingPipeline | null = null;
  private ssao: SSAO2RenderingPipeline | null = null;
  private glow: GlowLayer | null = null;
  private glowMeshes = new Set<Mesh>();
  private glowScanTimer = 0;
  private rain: ParticleSystem;
  private rainEmitter: Mesh;
  private casters: AbstractMesh[] = [];
  private receivers: AbstractMesh[] = [];
  private lightningTimer = 8;
  private flash = 0;
  /** Hours 0..24 */
  timeOfDay = 9.5;
  /** Game hours per real second. One game day = 24 real minutes. */
  timeScale = 1 / 60;
  rainIntensity = 0;
  targetRain = 0;
  nightFactor = 0;
  onThunder: (() => void) | null = null;

  constructor(
    private scene: Scene,
    private camera: Camera,
    quality: Quality,
  ) {
    scene.ambientColor = new Color3(0.3, 0.3, 0.3);
    this.hemi = new HemisphericLight("hemi", new Vector3(0.2, 1, 0.1), scene);
    this.hemi.groundColor = c3("#5a5548");
    this.sun = new DirectionalLight("sun", new Vector3(-0.4, -1, 0.3), scene);
    this.sun.position = new Vector3(0, 300, 0);

    this.sky = new SkyDome(scene);

    scene.fogMode = Scene.FOGMODE_EXP2;
    scene.fogDensity = 0.0011;

    this.rainEmitter = MeshBuilder.CreateBox("rain-emitter", { size: 0.1 }, scene);
    this.rainEmitter.isVisible = false;
    this.rain = new ParticleSystem("rain", 8000, scene);
    this.rain.particleTexture = softDotTexture(scene, "raindrop", "rgba(200,220,255,0.9)");
    this.rain.emitter = this.rainEmitter;
    this.rain.minEmitBox = new Vector3(-45, 0, -45);
    this.rain.maxEmitBox = new Vector3(45, 0, 45);
    this.rain.direction1 = new Vector3(-1, -30, 0.5);
    this.rain.direction2 = new Vector3(1, -32, -0.5);
    this.rain.minSize = 0.05;
    this.rain.maxSize = 0.09;
    this.rain.minScaleY = 8;
    this.rain.maxScaleY = 12;
    this.rain.billboardMode = ParticleSystem.BILLBOARDMODE_STRETCHED;
    this.rain.minLifeTime = 0.9;
    this.rain.maxLifeTime = 1.1;
    this.rain.minEmitPower = 1;
    this.rain.maxEmitPower = 1;
    this.rain.updateSpeed = 0.02;
    this.rain.color1 = new Color4(0.75, 0.82, 0.95, 0.55);
    this.rain.color2 = new Color4(0.75, 0.82, 0.95, 0.4);
    this.rain.colorDead = new Color4(0.75, 0.82, 0.95, 0);
    this.rain.blendMode = ParticleSystem.BLENDMODE_STANDARD;
    this.rain.emitRate = 0;
    this.rain.start();

    const ip = scene.imageProcessingConfiguration;
    ip.toneMappingEnabled = true;
    ip.toneMappingType = ImageProcessingConfiguration.TONEMAPPING_ACES;
    ip.exposure = 1.15;
    ip.contrast = 1.08;

    this.applyQuality(quality);
  }

  /** Cube map of the sky (and clouds) used for reflections on glass, water and paint. */
  get reflectionTexture(): RenderTargetTexture | null {
    return this.probe?.cubeTexture ?? null;
  }

  applyQuality(q: Quality) {
    const engine = this.scene.getEngine();
    this.shadowGen?.dispose();
    this.shadowGen = null;
    this.pipeline?.dispose();
    this.pipeline = null;
    this.ssao?.dispose();
    this.ssao = null;
    this.glow?.dispose();
    this.glow = null;

    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    engine.setHardwareScalingLevel(q === "low" ? 1.5 : q === "ultra" ? 1 / dpr : 1);
    this.sky.octaves = q === "low" ? 3 : q === "medium" ? 4 : 5;

    // Sky reflection probe: only renders the sky dome, refreshed when the sky changes noticeably.
    const size = PROBE_SIZE[q];
    if (!this.probe || this.probe.cubeTexture.getSize().width !== size) {
      this.probe?.dispose();
      const probe = new ReflectionProbe("sky-probe", size, this.scene, true, false, false);
      probe.renderList!.push(this.sky.mesh);
      probe.refreshRate = RenderTargetTexture.REFRESHRATE_RENDER_ONCE;
      probe.cubeTexture.clearColor = new Color4(0.7, 0.8, 0.9, 1);
      this.probe = probe;
      this.probeTime = -100;
      this.probeReadyChecks = 0;
      this.scene.environmentTexture = probe.cubeTexture;
    }

    if (q !== "low") {
      if (q === "medium") {
        const sg = new ShadowGenerator(2048, this.sun);
        sg.usePercentageCloserFiltering = true;
        sg.filteringQuality = ShadowGenerator.QUALITY_MEDIUM;
        sg.bias = 0.0015;
        sg.normalBias = 0.02;
        sg.darkness = 0.15;
        this.sun.autoUpdateExtends = false;
        this.sun.orthoLeft = -110;
        this.sun.orthoRight = 110;
        this.sun.orthoTop = 110;
        this.sun.orthoBottom = -110;
        this.sun.shadowMinZ = 1;
        this.sun.shadowMaxZ = 700;
        this.shadowGen = sg;
      } else {
        const csg = new CascadedShadowGenerator(q === "ultra" ? 4096 : 2048, this.sun);
        csg.numCascades = 4;
        csg.shadowMaxZ = 420;
        csg.lambda = 0.85;
        csg.stabilizeCascades = true;
        csg.usePercentageCloserFiltering = true;
        csg.filteringQuality = ShadowGenerator.QUALITY_MEDIUM;
        csg.bias = 0.002;
        csg.normalBias = 0.02;
        csg.darkness = 0.15;
        csg.depthClamp = true;
        this.sun.autoUpdateExtends = true;
        this.shadowGen = csg;
      }
      for (const m of this.casters) this.shadowGen.addShadowCaster(m, false);

      const p = new DefaultRenderingPipeline("post", true, this.scene, [this.camera]);
      p.fxaaEnabled = true;
      p.samples = q === "medium" ? 1 : 4;
      p.bloomEnabled = true;
      p.bloomThreshold = 0.8;
      p.bloomWeight = 0.3;
      p.bloomKernel = 64;
      p.bloomScale = 0.5;
      p.depthOfFieldEnabled = false;
      p.chromaticAberrationEnabled = false;
      p.grainEnabled = false;
      p.imageProcessingEnabled = true;
      const ipp = p.imageProcessing;
      ipp.toneMappingEnabled = true;
      ipp.toneMappingType = ImageProcessingConfiguration.TONEMAPPING_ACES;
      ipp.exposure = 1.12;
      ipp.contrast = 1.12;
      ipp.vignetteEnabled = true;
      ipp.vignetteWeight = 1.1;
      ipp.vignetteStretch = 0.2;
      ipp.vignetteColor = new Color4(0.05, 0.07, 0.12, 0);
      // Light stylised grade: richer colours, warm highlights, slightly cool shadows.
      const curves = new ColorCurves();
      curves.globalSaturation = 18;
      curves.highlightsHue = 40;
      curves.highlightsDensity = 12;
      curves.highlightsSaturation = 10;
      curves.shadowsHue = 220;
      curves.shadowsDensity = 18;
      curves.shadowsSaturation = 12;
      ipp.colorCurvesEnabled = true;
      ipp.colorCurves = curves;
      p.sharpenEnabled = q !== "medium";
      if (p.sharpenEnabled) p.sharpen.edgeAmount = 0.22;
      this.pipeline = p;
      if (q === "ultra" && !engine.isWebGPU) {
        // SSAO2 relies on the prepass renderer, which is not stable on WebGPU here.
        const ssao = new SSAO2RenderingPipeline("ssao", this.scene, { ssaoRatio: 0.5, blurRatio: 0.5 }, [this.camera]);
        ssao.radius = 1.6;
        ssao.totalStrength = 1.1;
        ssao.samples = 16;
        ssao.maxZ = 250;
        this.ssao = ssao;
      }

      // Selective glow for night lights (street lamps, signals, signs).
      const glow = new GlowLayer("night-glow", this.scene, {
        mainTextureRatio: q === "medium" ? 0.25 : 0.5,
        blurKernelSize: q === "medium" ? 32 : 48,
        camera: this.camera,
      });
      glow.intensity = 0;
      glow.isEnabled = false;
      this.glow = glow;
      for (const m of this.glowMeshes) glow.addIncludedOnlyMesh(m);
    } else {
      const ip = this.scene.imageProcessingConfiguration;
      ip.exposure = 1.15;
      ip.contrast = 1.08;
      ip.colorCurvesEnabled = false;
      ip.vignetteEnabled = false;
    }
    for (const m of this.receivers) m.receiveShadows = q !== "low";
    WorldQuality.set(q);
  }

  addCasters(meshes: AbstractMesh[]) {
    for (const m of meshes) {
      this.casters.push(m);
      this.shadowGen?.addShadowCaster(m, false);
    }
  }

  removeCaster(m: AbstractMesh) {
    const i = this.casters.indexOf(m);
    if (i >= 0) this.casters.splice(i, 1);
    this.shadowGen?.removeShadowCaster(m, false);
  }

  addReceivers(meshes: AbstractMesh[]) {
    for (const m of meshes) {
      this.receivers.push(m);
      m.receiveShadows = !!this.shadowGen;
    }
  }

  /** Meshes whose emissive colour should glow at night (medium quality and up). */
  addGlowMeshes(meshes: Mesh[]) {
    for (const m of meshes) {
      if (this.glowMeshes.has(m)) continue;
      this.glowMeshes.add(m);
      this.glow?.addIncludedOnlyMesh(m);
    }
  }

  private scanGlowMeshes() {
    const found: Mesh[] = [];
    for (const m of this.scene.meshes) {
      if ((m.metadata as { glow?: boolean } | null)?.glow && m instanceof Mesh && !this.glowMeshes.has(m)) found.push(m);
    }
    if (found.length) this.addGlowMeshes(found);
    for (const m of this.glowMeshes) {
      if (m.isDisposed()) {
        this.glowMeshes.delete(m);
        this.glow?.removeIncludedOnlyMesh(m);
      }
    }
  }

  update(dt: number, focus: Vector3) {
    this.timeOfDay = (this.timeOfDay + dt * this.timeScale) % 24;
    const t = this.timeOfDay;
    const elev = Math.sin(((t - 6) / 12) * Math.PI);
    const az = ((t - 6) / 12) * Math.PI + 0.6;
    const el = Math.max(elev, -0.3);
    const dir = new Vector3(-Math.cos(el) * Math.cos(az), -Math.sin(el), -Math.cos(el) * Math.sin(az) * 0.6 - 0.25).normalize();
    const toSun = dir.scale(-1);

    const sunset = clamp(1 - Math.abs(elev) * 4, 0, 1) * (elev > -0.05 ? 1 : 0.3);
    this.nightFactor = 1 - clamp(elev * 4 + 0.6, 0, 1);
    const storm = this.rainIntensity;
    const key = sampleKeys(elev);

    const moonLightDir = new Vector3(0.45, -0.75, 0.55).normalize();
    if (elev > 0.05) {
      this.sun.direction = dir;
      this.sun.diffuse = Color3.Lerp(key.light, c3("#c8d0dc"), storm * 0.7);
      this.sun.intensity = lerp(1.0, 0.8, sunset) * lerp(1, 0.35, storm) * clamp(elev * 6, 0.25, 1) * 1.6;
      this.sun.specular = this.sun.diffuse;
    } else {
      // Moonlight
      this.sun.direction = moonLightDir;
      this.sun.diffuse = c3("#9fb6ff");
      this.sun.specular = c3("#5a6a90");
      this.sun.intensity = 0.32 * (1 - storm * 0.5);
    }
    const night = this.nightFactor;
    this.hemi.diffuse = Color3.Lerp(Color3.Lerp(c3("#dcebff"), c3("#ffd9c0"), sunset * 0.6), c3("#6b82c4"), night);
    this.hemi.groundColor = Color3.Lerp(c3("#6e6452"), c3("#1c2233"), night);
    this.hemi.intensity = lerp(0.9, 0.55, night) * lerp(1, 0.85, storm) + this.flash * 2.5;

    // Sky dome
    const zenith = Color3.Lerp(key.zenith, STORM.zenith.scale(lerp(1, 0.3, night)), storm * 0.9);
    const horizon = Color3.Lerp(key.horizon, STORM.horizon.scale(lerp(1, 0.3, night)), storm * 0.9);
    const skyState: SkyState = {
      sunDir: toSun,
      moonDir: moonLightDir.scale(-1),
      zenith: zenith.add(new Color3(this.flash, this.flash, this.flash * 1.1).scale(0.6)),
      horizon,
      ground: horizon.scale(0.55),
      sun: key.sun,
      glow: key.glow.scale(1 - storm),
      cloudLit: Color3.Lerp(key.cloudLit, STORM.cloudLit.scale(lerp(1, 0.3, night)), storm),
      cloudShade: Color3.Lerp(key.cloudShade, STORM.cloudShade.scale(lerp(1, 0.3, night)), storm),
      cloudCover: lerp(0.42, 0.97, storm),
      night: night * (1 - storm),
      sunVisible: clamp((elev + 0.03) * 20, 0, 1) * (1 - storm),
    };
    this.sky.update(dt, skyState);

    // Fog follows the horizon, slightly desaturated towards the zenith so distant buildings melt into the sky.
    const fog = Color3.Lerp(horizon, zenith, 0.12);
    this.scene.fogColor = fog;
    this.scene.fogDensity = lerp(lerp(0.00085, 0.0011, sunset), 0.0042, storm) + night * 0.0002;
    this.scene.clearColor = new Color4(fog.r, fog.g, fog.b, 1);

    if (this.shadowGen instanceof ShadowGenerator && !(this.shadowGen instanceof CascadedShadowGenerator)) {
      this.sun.position = focus.subtract(this.sun.direction.scale(320));
    }
    if (this.shadowGen) this.shadowGen.darkness = lerp(0.12, 0.45, Math.max(night, storm * 0.8));

    // Post: stronger bloom at night so windows and lamps bloom, subtle in daylight.
    if (this.pipeline) {
      this.pipeline.bloomThreshold = lerp(0.82, 0.55, night);
      this.pipeline.bloomWeight = lerp(0.25, 0.45, night);
    }
    if (this.glow) {
      const gi = clamp((night - 0.15) * 1.6, 0, 1) * 0.85 + storm * 0.25;
      this.glow.intensity = gi;
      this.glow.isEnabled = gi > 0.02 && this.glowMeshes.size > 0;
    }
    this.glowScanTimer -= dt;
    if (this.glowScanTimer <= 0) {
      this.glowScanTimer = 2;
      this.scanGlowMeshes();
    }

    this.updateProbe(dt);

    // Weather
    this.rainIntensity += (this.targetRain - this.rainIntensity) * Math.min(1, dt * 0.3);
    this.rain.emitRate = this.rainIntensity * 5000;
    this.rainEmitter.position.set(this.camera.globalPosition.x, this.camera.globalPosition.y + 22, this.camera.globalPosition.z);
    this.flash = Math.max(0, this.flash - dt * 3);
    if (this.rainIntensity > 0.6) {
      this.lightningTimer -= dt;
      if (this.lightningTimer <= 0) {
        this.lightningTimer = 7 + Math.random() * 10;
        this.flash = 1;
        setTimeout(() => this.onThunder?.(), 600 + Math.random() * 900);
      }
    }
  }

  private updateProbe(dt: number) {
    const probe = this.probe;
    if (!probe) return;
    this.probeTimer -= dt;
    probe.position.copyFrom(this.camera.globalPosition);
    const ready = this.sky.material.isReady(this.sky.mesh);
    if (!ready) return;
    // Re-render a couple of times right after start-up (shader compile), then only when the sky changes.
    const dTime = Math.abs(this.timeOfDay - this.probeTime);
    const changed = Math.min(dTime, 24 - dTime) > 0.12 || Math.abs(this.rainIntensity - this.probeRain) > 0.06 || this.flash > 0.5;
    if ((changed && this.probeTimer <= 0) || this.probeReadyChecks < 3) {
      if (this.probeReadyChecks < 3 && this.probeTimer > 0) return;
      this.probeReadyChecks++;
      this.probeTimer = this.probeReadyChecks < 3 ? 0.5 : 1.5;
      this.probeTime = this.timeOfDay;
      this.probeRain = this.rainIntensity;
      probe.cubeTexture.resetRefreshCounter();
    }
  }
}
