import { Color3, MeshBuilder, StandardMaterial, type Mesh, type Scene } from "@babylonjs/core";

export interface MarkerOptions {
  x: number;
  z: number;
  color: string;
  label?: string;
  icon?: string;
  /** Ground ring radius in meters. */
  radius?: number;
  beam?: boolean;
  /** Search areas are drawn as circles on the map without a beam. */
  area?: boolean;
  follow?: () => { x: number; z: number } | null;
  /** Height offset for the ring (e.g. rescue targets up high). */
  y?: number;
  gps?: boolean;
}

export class Marker {
  x: number;
  z: number;
  y: number;
  readonly opts: MarkerOptions;
  beam?: Mesh;
  ring?: Mesh;

  constructor(opts: MarkerOptions) {
    this.opts = opts;
    this.x = opts.x;
    this.z = opts.z;
    this.y = opts.y ?? 0;
  }

  get color() {
    return this.opts.color;
  }
}

/** World-space objective markers (light beams + ground rings) also shown on the minimap. */
export class MarkerSystem {
  readonly markers: Marker[] = [];
  private t = 0;
  private mats = new Map<string, StandardMaterial>();

  constructor(private scene: Scene) {}

  private material(color: string, alpha: number) {
    const key = `${color}-${alpha}`;
    let m = this.mats.get(key);
    if (!m) {
      m = new StandardMaterial(`marker-${key}`, this.scene);
      m.emissiveColor = Color3.FromHexString(color);
      m.diffuseColor = Color3.Black();
      m.specularColor = Color3.Black();
      m.disableLighting = true;
      m.alpha = alpha;
      m.backFaceCulling = false;
      this.mats.set(key, m);
    }
    return m;
  }

  add(opts: MarkerOptions): Marker {
    const mk = new Marker(opts);
    if (opts.beam !== false && !opts.area) {
      const beam = MeshBuilder.CreateCylinder("beam", { height: 70, diameterTop: 1.6, diameterBottom: 2.2, tessellation: 12, cap: 0 }, this.scene);
      beam.material = this.material(opts.color, 0.28);
      beam.isPickable = false;
      beam.applyFog = false;
      mk.beam = beam;
      const ring = MeshBuilder.CreateTorus("ring", { diameter: (opts.radius ?? 2.5) * 2, thickness: 0.25, tessellation: 32 }, this.scene);
      ring.material = this.material(opts.color, 0.85);
      ring.isPickable = false;
      mk.ring = ring;
    }
    this.markers.push(mk);
    this.place(mk);
    return mk;
  }

  remove(mk: Marker | null | undefined) {
    if (!mk) return;
    const i = this.markers.indexOf(mk);
    if (i >= 0) this.markers.splice(i, 1);
    mk.beam?.dispose();
    mk.ring?.dispose();
  }

  clear() {
    for (const m of [...this.markers]) this.remove(m);
  }

  private place(mk: Marker) {
    if (mk.beam) mk.beam.position.set(mk.x, mk.y + 35, mk.z);
    if (mk.ring) {
      const s = 1 + Math.sin(this.t * 4) * 0.08;
      mk.ring.position.set(mk.x, mk.y + 0.3 + Math.sin(this.t * 2) * 0.1, mk.z);
      mk.ring.scaling.set(s, 1, s);
    }
  }

  update(dt: number, camera?: { x: number; z: number }) {
    this.t += dt;
    for (const mk of this.markers) {
      const p = mk.opts.follow?.();
      if (p) {
        mk.x = p.x;
        mk.z = p.z;
      }
      this.place(mk);
      if (mk.beam && camera) {
        // Fade the light beam when the camera is close so it doesn't tint the whole screen.
        const d = Math.hypot(mk.x - camera.x, mk.z - camera.z);
        mk.beam.visibility = Math.max(0, Math.min(1, (d - 6) / 25));
      }
    }
  }

  /** The marker the GPS should route to (last added with gps enabled). */
  get gpsTarget(): Marker | undefined {
    for (let i = this.markers.length - 1; i >= 0; i--) if (this.markers[i].opts.gps !== false && !this.markers[i].opts.area) return this.markers[i];
    return undefined;
  }
}
