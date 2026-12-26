import type { Settings } from "../core/settings";
import type { Role } from "../core/types";

export interface AudioState {
  inVehicle: boolean;
  speedRatio: number;
  throttle: number;
  siren: Role | null;
  horn: boolean;
  water: boolean;
  fireLevel: number;
  rain: number;
  paused: boolean;
}

const NOTE = (n: number) => 440 * Math.pow(2, (n - 69) / 12);

/** Fully procedural sound: no audio files are needed. */
export class AudioSystem {
  private ctx: AudioContext | null = null;
  private master!: GainNode;
  private sfx!: GainNode;
  private music!: GainNode;
  private noise!: AudioBuffer;
  private engine?: { o1: OscillatorNode; o2: OscillatorNode; f: BiquadFilterNode; g: GainNode };
  private siren?: { o: OscillatorNode; f: BiquadFilterNode; g: GainNode };
  private horn?: { o1: OscillatorNode; o2: OscillatorNode; g: GainNode };
  private loops: Record<string, { g: GainNode; f: BiquadFilterNode }> = {};
  private sirenT = 0;
  private musicStep = 0;
  private nextNoteTime = 0;
  private musicTimer: number | null = null;
  musicEnabled = true;

  constructor(private settings: Settings) {}

  /** Silences all output (e.g. while the tab is hidden). */
  suspend() {
    if (this.ctx?.state === "running") void this.ctx.suspend().catch(() => {});
  }

  /** Resumes output after suspend() or a browser autoplay block. Cheap; safe to call on every gesture. */
  resume() {
    if (this.ctx && this.ctx.state !== "running" && this.ctx.state !== "closed") void this.ctx.resume().catch(() => {});
  }

  /** Must be called from a user gesture. */
  init() {
    if (this.ctx) {
      void this.ctx.resume().catch(() => {});
      return;
    }
    const Ctx = window.AudioContext ?? (window as unknown as { webkitAudioContext: typeof AudioContext }).webkitAudioContext;
    if (!Ctx) return;
    const ctx = new Ctx();
    this.ctx = ctx;
    this.master = ctx.createGain();
    this.master.connect(ctx.destination);
    this.sfx = ctx.createGain();
    this.sfx.connect(this.master);
    this.music = ctx.createGain();
    this.music.connect(this.master);
    this.applyVolumes(this.settings);

    const len = ctx.sampleRate * 2;
    this.noise = ctx.createBuffer(1, len, ctx.sampleRate);
    const data = this.noise.getChannelData(0);
    for (let i = 0; i < len; i++) data[i] = Math.random() * 2 - 1;

    const o1 = ctx.createOscillator();
    const o2 = ctx.createOscillator();
    o1.type = "sawtooth";
    o2.type = "square";
    const f = ctx.createBiquadFilter();
    f.type = "lowpass";
    f.frequency.value = 400;
    const g = ctx.createGain();
    g.gain.value = 0;
    o1.connect(f);
    o2.connect(f);
    f.connect(g);
    g.connect(this.sfx);
    o1.start();
    o2.start();
    this.engine = { o1, o2, f, g };

    const so = ctx.createOscillator();
    so.type = "sawtooth";
    const sf = ctx.createBiquadFilter();
    sf.type = "lowpass";
    sf.frequency.value = 2200;
    const sg = ctx.createGain();
    sg.gain.value = 0;
    so.connect(sf);
    sf.connect(sg);
    sg.connect(this.sfx);
    so.start();
    this.siren = { o: so, f: sf, g: sg };

    const h1 = ctx.createOscillator();
    const h2 = ctx.createOscillator();
    h1.type = h2.type = "square";
    h1.frequency.value = 392;
    h2.frequency.value = 494;
    const hg = ctx.createGain();
    hg.gain.value = 0;
    const hf = ctx.createBiquadFilter();
    hf.type = "lowpass";
    hf.frequency.value = 1800;
    h1.connect(hf);
    h2.connect(hf);
    hf.connect(hg);
    hg.connect(this.sfx);
    h1.start();
    h2.start();
    this.horn = { o1: h1, o2: h2, g: hg };

    this.loops.water = this.noiseLoop("bandpass", 1800, 0.7);
    this.loops.fire = this.noiseLoop("lowpass", 700, 0.5);
    this.loops.rain = this.noiseLoop("highpass", 3000, 0.3);

    this.startMusic();
  }

  private noiseLoop(type: BiquadFilterType, freq: number, q: number) {
    const ctx = this.ctx!;
    const src = ctx.createBufferSource();
    src.buffer = this.noise;
    src.loop = true;
    const f = ctx.createBiquadFilter();
    f.type = type;
    f.frequency.value = freq;
    f.Q.value = q;
    const g = ctx.createGain();
    g.gain.value = 0;
    src.connect(f);
    f.connect(g);
    g.connect(this.sfx);
    src.start();
    return { g, f };
  }

  applyVolumes(s: Settings) {
    this.settings = s;
    if (!this.ctx) return;
    this.master.gain.value = s.masterVolume;
    this.sfx.gain.value = s.sfxVolume;
    this.music.gain.value = s.musicVolume * 0.35;
  }

  update(dt: number, st: AudioState) {
    const ctx = this.ctx;
    if (!ctx || !this.engine || !this.siren || !this.horn) return;
    const now = ctx.currentTime;
    const p = st.paused;
    const engineGain = !p && st.inVehicle ? 0.06 + st.throttle * 0.05 : 0;
    const base = 45 + st.speedRatio * 110 + st.throttle * 20;
    this.engine.o1.frequency.setTargetAtTime(base, now, 0.08);
    this.engine.o2.frequency.setTargetAtTime(base * 0.5, now, 0.08);
    this.engine.f.frequency.setTargetAtTime(300 + st.speedRatio * 900 + st.throttle * 400, now, 0.1);
    this.engine.g.gain.setTargetAtTime(engineGain, now, 0.1);

    this.sirenT += dt;
    let sirenGain = 0;
    if (st.siren && !p) {
      sirenGain = 0.07;
      let freq: number;
      if (st.siren === "police") {
        freq = 700 + (Math.sin(this.sirenT * Math.PI * 0.5) * 0.5 + 0.5) * 650;
      } else if (st.siren === "medic") {
        freq = Math.floor(this.sirenT / 0.55) % 2 === 0 ? 660 : 880;
      } else {
        freq = 520 + (Math.sin(this.sirenT * Math.PI * 0.3) * 0.5 + 0.5) * 520;
      }
      this.siren.o.frequency.setTargetAtTime(freq, now, 0.02);
    }
    this.siren.g.gain.setTargetAtTime(sirenGain, now, 0.05);
    this.horn.g.gain.setTargetAtTime(st.horn && !p ? 0.08 : 0, now, 0.02);
    this.loops.water.g.gain.setTargetAtTime(st.water && !p ? 0.18 : 0, now, 0.08);
    this.loops.fire.g.gain.setTargetAtTime(p ? 0 : Math.min(0.3, st.fireLevel * 0.3) * (0.7 + Math.random() * 0.6), now, 0.05);
    this.loops.rain.g.gain.setTargetAtTime(p ? 0 : st.rain * 0.12, now, 0.3);
  }

  private envOsc(type: OscillatorType, freqs: number[], dur: number, vol: number, delay = 0, dest?: AudioNode) {
    const ctx = this.ctx;
    if (!ctx) return;
    const t0 = ctx.currentTime + delay;
    const o = ctx.createOscillator();
    o.type = type;
    const step = dur / freqs.length;
    freqs.forEach((f, i) => o.frequency.setValueAtTime(f, t0 + i * step));
    const g = ctx.createGain();
    g.gain.setValueAtTime(0, t0);
    g.gain.linearRampToValueAtTime(vol, t0 + 0.01);
    g.gain.exponentialRampToValueAtTime(0.0001, t0 + dur);
    o.connect(g);
    g.connect(dest ?? this.sfx);
    o.start(t0);
    o.stop(t0 + dur + 0.05);
  }

  private noiseBurst(dur: number, vol: number, freq: number, type: BiquadFilterType = "lowpass", delay = 0) {
    const ctx = this.ctx;
    if (!ctx) return;
    const t0 = ctx.currentTime + delay;
    const src = ctx.createBufferSource();
    src.buffer = this.noise;
    const f = ctx.createBiquadFilter();
    f.type = type;
    f.frequency.value = freq;
    const g = ctx.createGain();
    g.gain.setValueAtTime(vol, t0);
    g.gain.exponentialRampToValueAtTime(0.0001, t0 + dur);
    src.connect(f);
    f.connect(g);
    g.connect(this.sfx);
    src.start(t0, Math.random());
    src.stop(t0 + dur + 0.05);
  }

  play(name: "click" | "open" | "close" | "success" | "fail" | "radio" | "ticket" | "impact" | "thunder" | "meow" | "xp" | "rank" | "spikes" | "pop" | "door", strength = 1) {
    if (!this.ctx) return;
    switch (name) {
      case "click":
        this.envOsc("triangle", [880], 0.06, 0.15);
        break;
      case "open":
        this.envOsc("triangle", [660, 990], 0.12, 0.15);
        break;
      case "close":
        this.envOsc("triangle", [990, 660], 0.12, 0.15);
        break;
      case "door":
        this.noiseBurst(0.12, 0.25, 600);
        break;
      case "success":
        [0, 4, 7, 12].forEach((n, i) => this.envOsc("triangle", [NOTE(72 + n)], 0.35, 0.18, i * 0.11));
        this.envOsc("sine", [NOTE(84)], 0.8, 0.12, 0.45);
        break;
      case "fail":
        [7, 4, 0].forEach((n, i) => this.envOsc("triangle", [NOTE(64 + n)], 0.35, 0.15, i * 0.15));
        break;
      case "radio":
        this.envOsc("square", [1200], 0.07, 0.08);
        this.envOsc("square", [1500], 0.07, 0.08, 0.1);
        this.noiseBurst(0.25, 0.06, 2500, "bandpass", 0.2);
        break;
      case "ticket":
        this.noiseBurst(0.15, 0.2, 4000, "highpass");
        this.envOsc("triangle", [1046], 0.1, 0.12, 0.15);
        break;
      case "impact":
        this.noiseBurst(0.25, Math.min(0.6, 0.15 + strength * 0.03), 500);
        this.envOsc("sine", [90, 50], 0.2, Math.min(0.4, strength * 0.03));
        break;
      case "thunder":
        this.noiseBurst(2.5, 0.5, 220);
        this.noiseBurst(1.5, 0.3, 120, "lowpass", 0.3);
        break;
      case "meow":
        this.envOsc("sine", [700, 900, 820, 600], 0.5, 0.18);
        break;
      case "xp":
        this.envOsc("sine", [NOTE(84), NOTE(88)], 0.18, 0.1);
        break;
      case "rank":
        [0, 4, 7, 12, 16, 19, 24].forEach((n, i) => this.envOsc("triangle", [NOTE(67 + n)], 0.3, 0.16, i * 0.08));
        break;
      case "spikes":
        this.noiseBurst(0.3, 0.3, 3000, "highpass");
        break;
      case "pop":
        this.noiseBurst(0.4, 0.5, 900);
        this.envOsc("sine", [200, 60], 0.3, 0.2);
        break;
    }
  }

  private startMusic() {
    const ctx = this.ctx!;
    this.nextNoteTime = ctx.currentTime + 0.2;
    // Bright, gentle loop: I - V - vi - IV in C major.
    const chords = [
      [48, 60, 64, 67],
      [43, 59, 62, 67],
      [45, 60, 64, 69],
      [41, 60, 65, 69],
    ];
    const melody = [76, 79, 81, 79, 76, 74, 72, 74, 76, 74, 72, 71, 72, 74, 76, 79];
    const tick = () => {
      if (!this.ctx) return;
      while (this.nextNoteTime < this.ctx.currentTime + 0.3) {
        const step = this.musicStep;
        const t = this.nextNoteTime - this.ctx.currentTime;
        const chord = chords[Math.floor(step / 8) % chords.length];
        if (this.musicEnabled) {
          if (step % 8 === 0) this.envOsc("sine", [NOTE(chord[0])], 1.6, 0.35, t, this.music);
          if (step % 2 === 0) this.envOsc("triangle", [NOTE(chord[1 + ((step / 2) % 3)] + 0)], 0.3, 0.12, t, this.music);
          if (step % 4 === 2) {
            const n = melody[(Math.floor(step / 2) + Math.floor(step / 32) * 3) % melody.length];
            this.envOsc("triangle", [NOTE(n)], 0.45, 0.1, t, this.music);
          }
        }
        this.musicStep++;
        this.nextNoteTime += 0.2;
      }
    };
    this.musicTimer = window.setInterval(tick, 50);
  }

  dispose() {
    if (this.musicTimer !== null) clearInterval(this.musicTimer);
    void this.ctx?.close();
  }
}
