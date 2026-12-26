import {
  Color3,
  Color4,
  MeshBuilder,
  ParticleSystem,
  PointLight,
  StandardMaterial,
  Vector3,
  type Mesh,
  type Scene,
} from "@babylonjs/core";
import { smokeTexture, softDotTexture } from "../world/textures";
import type { FireSim } from "./fireSim";

/** Particle-based visual effects: fire, smoke, water spray, sparks, confetti, hose line. */
export class Effects {
  private fire: ParticleSystem;
  private smoke: ParticleSystem;
  private fireLight: PointLight;
  private water: ParticleSystem;
  private waterEmitter = new Vector3();
  private sparks: ParticleSystem;
  private sparkEmitter = new Vector3();
  private confetti: ParticleSystem;
  private confettiEmitter = new Vector3();
  private hose: Mesh | null = null;
  private hoseMat: StandardMaterial;
  sim: FireSim | null = null;
  private t = 0;

  constructor(private scene: Scene) {
    const dot = softDotTexture(scene);
    const smokeTex = smokeTexture(scene);

    this.fire = new ParticleSystem("fire", 1600, scene);
    this.fire.particleTexture = dot;
    this.fire.emitter = Vector3.Zero();
    this.fire.startPositionFunction = (_m, pos) => {
      const c = this.pickCell();
      if (!c) {
        pos.set(0, -100, 0);
        return;
      }
      pos.set(c.x + (Math.random() - 0.5) * 2.2 + c.nx * 0.3, c.y + (Math.random() - 0.5) * 1.4, c.z + (Math.random() - 0.5) * 2.2 + c.nz * 0.3);
    };
    this.fire.direction1 = new Vector3(-0.4, 2.2, -0.4);
    this.fire.direction2 = new Vector3(0.4, 3.6, 0.4);
    this.fire.minEmitPower = 0.8;
    this.fire.maxEmitPower = 1.4;
    this.fire.minLifeTime = 0.5;
    this.fire.maxLifeTime = 1.1;
    this.fire.addSizeGradient(0, 1.1, 1.5);
    this.fire.addSizeGradient(0.5, 1.8, 2.4);
    this.fire.addSizeGradient(1, 0.3, 0.5);
    this.fire.addColorGradient(0, new Color4(1, 0.95, 0.5, 0.9));
    this.fire.addColorGradient(0.35, new Color4(1, 0.55, 0.1, 0.8));
    this.fire.addColorGradient(0.75, new Color4(0.9, 0.2, 0.05, 0.5));
    this.fire.addColorGradient(1, new Color4(0.3, 0.05, 0.02, 0));
    this.fire.blendMode = ParticleSystem.BLENDMODE_ADD;
    this.fire.minAngularSpeed = -1;
    this.fire.maxAngularSpeed = 1;
    this.fire.emitRate = 0;
    this.fire.start();

    this.smoke = new ParticleSystem("smoke", 900, scene);
    this.smoke.particleTexture = smokeTex;
    this.smoke.emitter = Vector3.Zero();
    this.smoke.startPositionFunction = (_m, pos) => {
      const c = this.pickCell();
      if (!c) {
        pos.set(0, -100, 0);
        return;
      }
      pos.set(c.x + (Math.random() - 0.5) * 2, c.y + 1.5, c.z + (Math.random() - 0.5) * 2);
    };
    this.smoke.direction1 = new Vector3(0.2, 2, -0.2);
    this.smoke.direction2 = new Vector3(1.2, 3.5, 0.6);
    this.smoke.minEmitPower = 1;
    this.smoke.maxEmitPower = 1.6;
    this.smoke.minLifeTime = 3;
    this.smoke.maxLifeTime = 5;
    this.smoke.addSizeGradient(0, 1.5, 2.5);
    this.smoke.addSizeGradient(1, 6, 9);
    this.smoke.addColorGradient(0, new Color4(0.25, 0.25, 0.27, 0));
    this.smoke.addColorGradient(0.15, new Color4(0.3, 0.3, 0.32, 0.45));
    this.smoke.addColorGradient(1, new Color4(0.5, 0.5, 0.52, 0));
    this.smoke.blendMode = ParticleSystem.BLENDMODE_STANDARD;
    this.smoke.minAngularSpeed = -0.4;
    this.smoke.maxAngularSpeed = 0.4;
    this.smoke.emitRate = 0;
    this.smoke.start();

    this.fireLight = new PointLight("fire-light", new Vector3(0, -100, 0), scene);
    this.fireLight.diffuse = Color3.FromHexString("#ff8a2a");
    this.fireLight.specular = Color3.Black();
    this.fireLight.range = 35;
    this.fireLight.intensity = 0;

    this.water = new ParticleSystem("water", 1500, scene);
    this.water.particleTexture = dot;
    this.water.emitter = this.waterEmitter;
    this.water.minEmitBox = new Vector3(-0.05, -0.05, -0.05);
    this.water.maxEmitBox = new Vector3(0.05, 0.05, 0.05);
    this.water.minEmitPower = 1;
    this.water.maxEmitPower = 1.1;
    this.water.minLifeTime = 1.2;
    this.water.maxLifeTime = 1.6;
    this.water.gravity = new Vector3(0, -9.8, 0);
    this.water.addSizeGradient(0, 0.25, 0.35);
    this.water.addSizeGradient(1, 0.9, 1.3);
    this.water.color1 = new Color4(0.75, 0.88, 1, 0.75);
    this.water.color2 = new Color4(0.6, 0.8, 1, 0.6);
    this.water.colorDead = new Color4(0.8, 0.9, 1, 0);
    this.water.blendMode = ParticleSystem.BLENDMODE_STANDARD;
    this.water.emitRate = 0;
    this.water.start();

    this.sparks = new ParticleSystem("sparks", 400, scene);
    this.sparks.particleTexture = dot;
    this.sparks.emitter = this.sparkEmitter;
    this.sparks.direction1 = new Vector3(-4, 3, -4);
    this.sparks.direction2 = new Vector3(4, 7, 4);
    this.sparks.minEmitPower = 0.6;
    this.sparks.maxEmitPower = 1.2;
    this.sparks.minLifeTime = 0.25;
    this.sparks.maxLifeTime = 0.6;
    this.sparks.minSize = 0.08;
    this.sparks.maxSize = 0.18;
    this.sparks.gravity = new Vector3(0, -12, 0);
    this.sparks.color1 = new Color4(1, 0.9, 0.4, 1);
    this.sparks.color2 = new Color4(1, 0.6, 0.2, 1);
    this.sparks.colorDead = new Color4(1, 0.3, 0, 0);
    this.sparks.blendMode = ParticleSystem.BLENDMODE_ADD;
    this.sparks.emitRate = 0;
    this.sparks.start();

    this.confetti = new ParticleSystem("confetti", 600, scene);
    this.confetti.particleTexture = dot;
    this.confetti.emitter = this.confettiEmitter;
    this.confetti.direction1 = new Vector3(-5, 9, -5);
    this.confetti.direction2 = new Vector3(5, 14, 5);
    this.confetti.minEmitPower = 0.8;
    this.confetti.maxEmitPower = 1.2;
    this.confetti.minLifeTime = 2.5;
    this.confetti.maxLifeTime = 3.5;
    this.confetti.minSize = 0.2;
    this.confetti.maxSize = 0.35;
    this.confetti.gravity = new Vector3(0, -7, 0);
    this.confetti.color1 = new Color4(1, 0.2, 0.4, 1);
    this.confetti.color2 = new Color4(0.2, 0.6, 1, 1);
    this.confetti.colorDead = new Color4(1, 0.9, 0.2, 0);
    this.confetti.blendMode = ParticleSystem.BLENDMODE_STANDARD;
    this.confetti.emitRate = 0;
    this.confetti.start();

    this.hoseMat = new StandardMaterial("hose-mat", scene);
    this.hoseMat.diffuseColor = Color3.FromHexString("#e8d9a8");
    this.hoseMat.specularColor = new Color3(0.1, 0.1, 0.1);
  }

  private pickCell() {
    const sim = this.sim;
    if (!sim) return null;
    let total = 0;
    for (const c of sim.cells) total += c.intensity;
    if (total <= 0) return null;
    let r = Math.random() * total;
    for (const c of sim.cells) {
      r -= c.intensity;
      if (r <= 0) return c;
    }
    return null;
  }

  update(dt: number) {
    this.t += dt;
    const sim = this.sim;
    if (sim) {
      const total = sim.totalIntensity();
      this.fire.emitRate = Math.min(1100, total * 55);
      this.smoke.emitRate = Math.min(220, total * 9);
      if (total > 0) {
        let x = 0;
        let y = 0;
        let z = 0;
        for (const c of sim.cells) {
          x += c.x * c.intensity;
          y += c.y * c.intensity;
          z += c.z * c.intensity;
        }
        this.fireLight.position.set(x / total, y / total + 2, z / total);
        this.fireLight.intensity = Math.min(3, total * 0.25) * (0.85 + Math.sin(this.t * 23) * 0.08 + Math.sin(this.t * 7) * 0.07);
      } else this.fireLight.intensity = 0;
    } else {
      this.fire.emitRate = 0;
      this.smoke.emitRate = 0;
      this.fireLight.intensity = 0;
    }
  }

  setWater(on: boolean, x = 0, y = 0, z = 0, dx = 0, dy = 0, dz = 0, power = 1) {
    this.water.emitRate = on ? 500 : 0;
    if (!on) return;
    this.waterEmitter.set(x, y, z);
    const sp = 17 * power;
    this.water.direction1 = new Vector3(dx * sp - 0.6, dy * sp + 2.2, dz * sp - 0.6);
    this.water.direction2 = new Vector3(dx * sp + 0.6, dy * sp + 3.2, dz * sp + 0.6);
  }

  burstSparks(x: number, y: number, z: number, count: number) {
    this.sparkEmitter.set(x, y, z);
    this.sparks.manualEmitCount = Math.min(80, Math.floor(count));
  }

  burstConfetti(x: number, y: number, z: number) {
    this.confettiEmitter.set(x, y, z);
    this.confetti.manualEmitCount = 450;
  }

  /** Draws a sagging hose between two points, or hides it when `from` is null. */
  setHose(from: Vector3 | null, to?: Vector3) {
    if (!from || !to) {
      this.hose?.setEnabled(false);
      return;
    }
    const path: Vector3[] = [];
    const n = 10;
    const len = Vector3.Distance(from, to);
    for (let i = 0; i <= n; i++) {
      const t = i / n;
      const p = Vector3.Lerp(from, to, t);
      p.y = Math.max(0.2, p.y - Math.sin(t * Math.PI) * Math.min(3, len * 0.15));
      path.push(p);
    }
    if (!this.hose) {
      this.hose = MeshBuilder.CreateTube("hose", { path, radius: 0.06, tessellation: 6, updatable: true }, this.scene);
      this.hose.material = this.hoseMat;
      this.hose.isPickable = false;
    } else {
      MeshBuilder.CreateTube("hose", { path, radius: 0.06, tessellation: 6, instance: this.hose });
      this.hose.setEnabled(true);
    }
  }
}
