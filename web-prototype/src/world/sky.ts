import { Color3, Effect, Mesh, MeshBuilder, ShaderLanguage, ShaderMaterial, ShaderStore, Vector3, Vector4, type Scene } from "@babylonjs/core";

/**
 * Stylised procedural sky dome: gradient + sunset glow + sun/moon discs + animated fbm clouds + stars,
 * all in a single draw call. GLSL for WebGL, WGSL for WebGPU.
 */
const GLSL_VERTEX = /* glsl */ `
precision highp float;
attribute vec3 position;
uniform mat4 worldViewProjection;
varying vec3 vDir;
void main(void) {
  vDir = position;
  gl_Position = worldViewProjection * vec4(position, 1.0);
}
`;

const GLSL_FRAGMENT = /* glsl */ `
precision highp float;
varying vec3 vDir;
uniform vec3 sunDir;
uniform vec3 moonDir;
uniform vec3 zenithColor;
uniform vec3 horizonColor;
uniform vec3 groundColor;
uniform vec3 sunColor;
uniform vec3 glowColor;
uniform vec3 cloudLit;
uniform vec3 cloudShade;
uniform vec4 params;
uniform vec4 params2;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vnoise(vec2 p) {
  vec2 i = floor(p);
  vec2 f = fract(p);
  f = f * f * (3.0 - 2.0 * f);
  return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}
float fbm(vec2 p, float oct) {
  float v = 0.0;
  float a = 0.5;
  for (int i = 0; i < 6; i++) {
    if (float(i) >= oct) break;
    v += a * vnoise(p);
    p = p * 2.03 + vec2(17.1, 9.2);
    a *= 0.5;
  }
  return v;
}
vec3 rrtOdt(vec3 v) {
  vec3 a = v * (v + 0.0245786) - 0.000090537;
  vec3 b = v * (0.983729 * v + 0.4329510) + 0.238081;
  return a / b;
}
vec3 aces(vec3 c) {
  mat3 inM = mat3(0.59719, 0.07600, 0.02840, 0.35458, 0.90834, 0.13383, 0.04823, 0.01566, 0.83777);
  mat3 outM = mat3(1.60475, -0.10208, -0.00327, -0.53108, 1.10813, -0.07276, -0.07367, -0.00605, 1.07602);
  return clamp(outM * rrtOdt(inM * c), 0.0, 1.0);
}

void main(void) {
  vec3 d = normalize(vDir);
  float time = params.x;
  float cover = params.y;
  float night = params.z;
  float sunVis = params.w;
  float hy = max(d.y, 0.0);
  vec3 col = mix(horizonColor, zenithColor, pow(hy, 0.42));
  float sd = max(dot(d, sunDir), 0.0);
  float band = pow(1.0 - hy, 5.0);
  col += glowColor * (pow(sd, 3.0) * band * 0.85 + pow(sd, 32.0) * 0.35);
  if (d.y < 0.0) col = mix(horizonColor, groundColor, smoothstep(0.0, 0.2, -d.y));

  // Stars
  vec2 sp = vec2(atan(d.z, d.x) * 95.0, d.y * 150.0);
  vec2 cell = floor(sp);
  vec2 jitter = vec2(hash(cell + 3.7), hash(cell + 9.1)) - 0.5;
  float sh = hash(cell);
  float star = step(0.975, sh) * (1.0 - smoothstep(0.0, 0.32, length(fract(sp) - 0.5 - jitter * 0.4))) * (0.5 + (sh - 0.975) * 30.0);
  float starMask = night * smoothstep(0.02, 0.2, d.y);

  // Sun & moon discs
  float disc = smoothstep(0.99935, 0.99965, sd);
  vec3 sunAdd = sunColor * (disc * 6.0 + pow(sd, 350.0) * 1.2 + pow(sd, 12.0) * 0.12) * sunVis;
  float md = max(dot(d, moonDir), 0.0);
  float moon = smoothstep(0.99955, 0.99975, md);
  vec3 moonAdd = vec3(0.55, 0.62, 0.85) * pow(md, 300.0) * 0.45 * night;

  // Clouds projected on a virtual plane
  float cloud = 0.0;
  vec3 cc = vec3(0.0);
  if (d.y > 0.0 && cover > 0.001) {
    vec2 uv = d.xz / (d.y + 0.12) * 0.55 + vec2(time * 0.0035, time * 0.0012);
    float n = fbm(uv, params2.w);
    cloud = smoothstep(1.0 - cover, 1.0 - cover + 0.32, n) * smoothstep(0.0, 0.22, d.y);
    float n2 = fbm(uv + sunDir.xz * 0.06, params2.w);
    float lit = clamp((n - n2) * 4.0 + 0.55, 0.0, 1.0);
    cc = mix(cloudShade, cloudLit, lit);
    cc += sunColor * pow(sd, 6.0) * 0.35 * sunVis * (1.0 - cloud);
  }
  col += sunAdd * (1.0 - cloud);
  col += moonAdd;
  col = mix(col, vec3(0.93, 0.95, 1.0) * 1.15, moon * night * (1.0 - cloud));
  col += vec3(star) * starMask * (1.0 - cloud) * (1.0 - moon);
  col = mix(col, cc, cloud * 0.92);

  if (params2.x > 0.5) {
    col = pow(max(col, vec3(0.0)), vec3(2.2)) * params2.y;
    col = pow(aces(col), vec3(1.0 / 2.2));
  }
  gl_FragColor = vec4(col, 1.0);
}
`;

const WGSL_VERTEX = /* wgsl */ `
attribute position : vec3<f32>;
uniform worldViewProjection : mat4x4<f32>;
varying vDir : vec3<f32>;
@vertex
fn main(input : VertexInputs) -> FragmentInputs {
  vertexOutputs.vDir = vertexInputs.position;
  vertexOutputs.position = uniforms.worldViewProjection * vec4<f32>(vertexInputs.position, 1.0);
}
`;

const WGSL_FRAGMENT = /* wgsl */ `
varying vDir : vec3<f32>;
uniform sunDir : vec3<f32>;
uniform moonDir : vec3<f32>;
uniform zenithColor : vec3<f32>;
uniform horizonColor : vec3<f32>;
uniform groundColor : vec3<f32>;
uniform sunColor : vec3<f32>;
uniform glowColor : vec3<f32>;
uniform cloudLit : vec3<f32>;
uniform cloudShade : vec3<f32>;
uniform params : vec4<f32>;
uniform params2 : vec4<f32>;

fn hash(p : vec2<f32>) -> f32 { return fract(sin(dot(p, vec2<f32>(127.1, 311.7))) * 43758.5453); }
fn vnoise(p : vec2<f32>) -> f32 {
  let i = floor(p);
  var f = fract(p);
  f = f * f * (vec2<f32>(3.0) - 2.0 * f);
  return mix(mix(hash(i), hash(i + vec2<f32>(1.0, 0.0)), f.x), mix(hash(i + vec2<f32>(0.0, 1.0)), hash(i + vec2<f32>(1.0, 1.0)), f.x), f.y);
}
fn fbm(p0 : vec2<f32>, oct : f32) -> f32 {
  var v = 0.0;
  var a = 0.5;
  var p = p0;
  for (var i = 0; i < 6; i++) {
    if (f32(i) >= oct) { break; }
    v += a * vnoise(p);
    p = p * 2.03 + vec2<f32>(17.1, 9.2);
    a *= 0.5;
  }
  return v;
}
fn rrtOdt(v : vec3<f32>) -> vec3<f32> {
  let a = v * (v + 0.0245786) - 0.000090537;
  let b = v * (0.983729 * v + 0.4329510) + 0.238081;
  return a / b;
}
fn aces(c : vec3<f32>) -> vec3<f32> {
  let inM = mat3x3<f32>(0.59719, 0.07600, 0.02840, 0.35458, 0.90834, 0.13383, 0.04823, 0.01566, 0.83777);
  let outM = mat3x3<f32>(1.60475, -0.10208, -0.00327, -0.53108, 1.10813, -0.07276, -0.07367, -0.00605, 1.07602);
  return clamp(outM * rrtOdt(inM * c), vec3<f32>(0.0), vec3<f32>(1.0));
}

@fragment
fn main(input : FragmentInputs) -> FragmentOutputs {
  let d = normalize(fragmentInputs.vDir);
  let time = uniforms.params.x;
  let cover = uniforms.params.y;
  let night = uniforms.params.z;
  let sunVis = uniforms.params.w;
  let hy = max(d.y, 0.0);
  var col = mix(uniforms.horizonColor, uniforms.zenithColor, vec3<f32>(pow(hy, 0.42)));
  let sd = max(dot(d, uniforms.sunDir), 0.0);
  let band = pow(1.0 - hy, 5.0);
  col += uniforms.glowColor * (pow(sd, 3.0) * band * 0.85 + pow(sd, 32.0) * 0.35);
  if (d.y < 0.0) {
    col = mix(uniforms.horizonColor, uniforms.groundColor, vec3<f32>(smoothstep(0.0, 0.2, -d.y)));
  }

  let sp = vec2<f32>(atan2(d.z, d.x) * 95.0, d.y * 150.0);
  let cell = floor(sp);
  let jitter = vec2<f32>(hash(cell + 3.7), hash(cell + 9.1)) - 0.5;
  let sh = hash(cell);
  let star = step(0.975, sh) * (1.0 - smoothstep(0.0, 0.32, length(fract(sp) - 0.5 - jitter * 0.4))) * (0.5 + (sh - 0.975) * 30.0);
  let starMask = night * smoothstep(0.02, 0.2, d.y);

  let disc = smoothstep(0.99935, 0.99965, sd);
  let sunAdd = uniforms.sunColor * (disc * 6.0 + pow(sd, 350.0) * 1.2 + pow(sd, 12.0) * 0.12) * sunVis;
  let md = max(dot(d, uniforms.moonDir), 0.0);
  let moon = smoothstep(0.99955, 0.99975, md);
  let moonAdd = vec3<f32>(0.55, 0.62, 0.85) * pow(md, 300.0) * 0.45 * night;

  var cloud = 0.0;
  var cc = vec3<f32>(0.0);
  if (d.y > 0.0 && cover > 0.001) {
    let uv = d.xz / (d.y + 0.12) * 0.55 + vec2<f32>(time * 0.0035, time * 0.0012);
    let n = fbm(uv, uniforms.params2.w);
    cloud = smoothstep(1.0 - cover, 1.0 - cover + 0.32, n) * smoothstep(0.0, 0.22, d.y);
    let n2 = fbm(uv + uniforms.sunDir.xz * 0.06, uniforms.params2.w);
    let lit = clamp((n - n2) * 4.0 + 0.55, 0.0, 1.0);
    cc = mix(uniforms.cloudShade, uniforms.cloudLit, vec3<f32>(lit));
    cc += uniforms.sunColor * pow(sd, 6.0) * 0.35 * sunVis * (1.0 - cloud);
  }
  col += sunAdd * (1.0 - cloud);
  col += moonAdd;
  col = mix(col, vec3<f32>(0.93, 0.95, 1.0) * 1.15, vec3<f32>(moon * night * (1.0 - cloud)));
  col += vec3<f32>(star) * starMask * (1.0 - cloud) * (1.0 - moon);
  col = mix(col, cc, vec3<f32>(cloud * 0.92));

  if (uniforms.params2.x > 0.5) {
    col = pow(max(col, vec3<f32>(0.0)), vec3<f32>(2.2)) * uniforms.params2.y;
    col = pow(aces(col), vec3<f32>(1.0 / 2.2));
  }
  fragmentOutputs.color = vec4<f32>(col, 1.0);
}
`;

let registered = false;
function register() {
  if (registered) return;
  registered = true;
  Effect.ShadersStore["rcSkyVertexShader"] = GLSL_VERTEX;
  Effect.ShadersStore["rcSkyFragmentShader"] = GLSL_FRAGMENT;
  ShaderStore.ShadersStoreWGSL["rcSkyVertexShader"] = WGSL_VERTEX;
  ShaderStore.ShadersStoreWGSL["rcSkyFragmentShader"] = WGSL_FRAGMENT;
}

export interface SkyState {
  sunDir: Vector3;
  moonDir: Vector3;
  zenith: Color3;
  horizon: Color3;
  ground: Color3;
  sun: Color3;
  glow: Color3;
  cloudLit: Color3;
  cloudShade: Color3;
  cloudCover: number;
  night: number;
  sunVisible: number;
}

export class SkyDome {
  readonly mesh: Mesh;
  readonly material: ShaderMaterial;
  private time = 0;
  octaves = 5;

  constructor(private scene: Scene) {
    register();
    const webgpu = scene.getEngine().isWebGPU;
    this.material = new ShaderMaterial(
      "rc-sky",
      scene,
      { vertex: "rcSky", fragment: "rcSky" },
      {
        attributes: ["position"],
        uniforms: [
          "worldViewProjection", "sunDir", "moonDir", "zenithColor", "horizonColor", "groundColor", "sunColor", "glowColor",
          "cloudLit", "cloudShade", "params", "params2",
        ],
        shaderLanguage: webgpu ? ShaderLanguage.WGSL : ShaderLanguage.GLSL,
      },
    );
    this.material.backFaceCulling = false;
    this.material.disableDepthWrite = true;
    this.mesh = MeshBuilder.CreateSphere("sky-dome", { diameter: 5000, segments: 24, sideOrientation: Mesh.BACKSIDE }, scene);
    this.mesh.material = this.material;
    this.mesh.infiniteDistance = true;
    this.mesh.isPickable = false;
    this.mesh.applyFog = false;
    this.mesh.renderingGroupId = 0;
    this.mesh.alwaysSelectAsActiveMesh = true;
    this.mesh.doNotSyncBoundingInfo = true;
  }

  update(dt: number, s: SkyState) {
    this.time += dt;
    const m = this.material;
    const ip = this.scene.imageProcessingConfiguration;
    m.setVector3("sunDir", s.sunDir);
    m.setVector3("moonDir", s.moonDir);
    m.setColor3("zenithColor", s.zenith);
    m.setColor3("horizonColor", s.horizon);
    m.setColor3("groundColor", s.ground);
    m.setColor3("sunColor", s.sun);
    m.setColor3("glowColor", s.glow);
    m.setColor3("cloudLit", s.cloudLit);
    m.setColor3("cloudShade", s.cloudShade);
    m.setVector4("params", new Vector4(this.time, s.cloudCover, s.night, s.sunVisible));
    const tonemapInShader = ip.isEnabled && ip.toneMappingEnabled && !ip.applyByPostProcess;
    m.setVector4("params2", new Vector4(tonemapInShader ? 1 : 0, ip.exposure, 0, this.octaves));
  }
}
