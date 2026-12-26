// Vite/rolldown plugin: makes `import { X } from "@babylonjs/core"` tree-shakeable in production builds.
//
// The root entry of @babylonjs/core re-exports *everything* through `index.js` files, which the
// package marks as side-effectful, so a single root import drags ~7 MB of Babylon into the bundle.
// This plugin redirects the bare "@babylonjs/core" specifier (only for our own sources) to a
// generated module that re-exports exactly the used names from their deep, self-registering
// (non-".pure") modules. Babylon 9 deep modules register their own scene components / engine
// extensions, so behaviour is identical while unused code is dropped.
//
// Disable with RC_FULL_BABYLON=1 (falls back to the full root import).
import { existsSync, readFileSync, readdirSync, statSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import type { Plugin } from "vite";

const VIRTUAL = "\0babylon-slim";

/** Side-effect imports the root index performs that are not owned by any class module. */
const ROOT_SIDE_EFFECTS = [
  "Misc/symbolMetadataPolyfill.js",
  "Shaders/ShadersInclude/sceneFragmentDeclaration.js",
  "Buffers/buffer.align.js",
  "Engines/AbstractEngine/abstractEngine.textureSelector.js",
  "Engines/Extensions/engine.textureSelector.js",
  "Materials/material.decalMap.js",
  "Meshes/abstractMesh.decalMap.js",
  "Meshes/thinInstanceMesh.js",
  "Meshes/instancedMesh.js",
  "Particles/particleSystemComponent.js",
];

const EXPORT_STAR = /export\s*\*\s*from\s*["']([^"']+)["']/g;
const EXPORT_STAR_AS = /export\s*\*\s*as\s+([A-Za-z_$][\w$]*)\s*from/g;
const EXPORT_LIST = /export\s*\{([^}]*)\}/g;
const EXPORT_DECL = /export\s+(?:declare\s+)?(?:abstract\s+)?(?:async\s+)?(?:class|function\*?|const|let|var|enum)\s+([A-Za-z_$][\w$]*)/g;

function stripComments(src: string) {
  return src.replace(/\/\*[\s\S]*?\*\//g, "").replace(/^\s*\/\/.*$/gm, "");
}

/** Builds a map: exported name -> absolute path of the (non-index) module that provides it. */
function buildExportMap(root: string): Map<string, string> {
  const exportsCache = new Map<string, Set<string>>();
  const exportsOf = (file: string, stack = new Set<string>()): Set<string> => {
    const cached = exportsCache.get(file);
    if (cached) return cached;
    const names = new Set<string>();
    if (stack.has(file) || !existsSync(file)) return names;
    stack.add(file);
    const src = stripComments(readFileSync(file, "utf8"));
    for (const m of src.matchAll(EXPORT_STAR)) for (const n of exportsOf(resolve(dirname(file), m[1]), stack)) names.add(n);
    for (const m of src.matchAll(EXPORT_STAR_AS)) names.add(m[1]);
    for (const m of src.matchAll(EXPORT_LIST)) {
      for (const part of m[1].split(",")) {
        const p = part.trim().replace(/^type\s+/, "");
        if (!p) continue;
        const as = p.split(/\s+as\s+/);
        const name = (as[1] ?? as[0]).trim();
        if (name && name !== "default") names.add(name);
      }
    }
    for (const m of src.matchAll(EXPORT_DECL)) names.add(m[1]);
    stack.delete(file);
    exportsCache.set(file, names);
    return names;
  };

  const map = new Map<string, string>();
  const visitIndex = (file: string, seen: Set<string>) => {
    if (seen.has(file) || !existsSync(file)) return;
    seen.add(file);
    const src = stripComments(readFileSync(file, "utf8"));
    for (const m of src.matchAll(EXPORT_STAR)) {
      const child = resolve(dirname(file), m[1]);
      if (/[\\/]index\.js$/.test(child)) visitIndex(child, seen);
      else for (const n of exportsOf(child)) if (!map.has(n)) map.set(n, child);
    }
    // `export { A } from "./x.js"` in an index file.
    for (const m of src.matchAll(/export\s*\{([^}]*)\}\s*from\s*["']([^"']+)["']/g)) {
      const child = resolve(dirname(file), m[2]);
      for (const part of m[1].split(",")) {
        const as = part.trim().split(/\s+as\s+/);
        const name = (as[1] ?? as[0]).trim();
        if (name && !map.has(name)) map.set(name, child);
      }
    }
  };
  visitIndex(join(root, "index.js"), new Set());
  return map;
}

function collectSources(dir: string, out: string[] = []) {
  for (const entry of readdirSync(dir)) {
    const p = join(dir, entry);
    if (statSync(p).isDirectory()) collectSources(p, out);
    else if (/\.(ts|tsx|js|mjs)$/.test(entry)) out.push(p);
  }
  return out;
}

/** Names imported (as values) from the bare "@babylonjs/core" specifier anywhere in `srcDir`. */
function usedNames(srcDir: string): Set<string> {
  const names = new Set<string>();
  const re = /(?:import|export)\s+(type\s+)?\{([^}]*)\}\s*from\s*["']@babylonjs\/core["']/g;
  for (const file of collectSources(srcDir)) {
    const src = readFileSync(file, "utf8");
    for (const m of src.matchAll(re)) {
      if (m[1]) continue;
      for (const part of m[2].split(",")) {
        const p = part.trim();
        if (!p || p.startsWith("type ")) continue;
        names.add(p.split(/\s+as\s+/)[0].trim());
      }
    }
    if (/import\s+\*\s+as\s+\w+\s+from\s*["']@babylonjs\/core["']/.test(src)) names.add("*");
  }
  return names;
}

export function babylonSlim(options: { srcDir: string; enabled?: boolean }): Plugin {
  const root = resolve("node_modules/@babylonjs/core");
  let code = "";
  return {
    name: "rescue-city:babylon-slim",
    apply: "build",
    enforce: "pre",
    buildStart() {
      if (options.enabled === false) return;
      const used = usedNames(options.srcDir);
      if (used.has("*")) {
        this.warn("namespace import of @babylonjs/core found; slim mode disabled");
        code = "";
        return;
      }
      const map = buildExportMap(root);
      const byModule = new Map<string, string[]>();
      for (const name of [...used].sort()) {
        const mod = map.get(name);
        if (!mod) {
          this.error(`babylon-slim: cannot find module exporting "${name}" in @babylonjs/core`);
        }
        let list = byModule.get(mod!);
        if (!list) byModule.set(mod!, (list = []));
        list.push(name);
      }
      const lines = ROOT_SIDE_EFFECTS.map((p) => `import ${JSON.stringify(join(root, p).replace(/\\/g, "/"))};`);
      for (const [mod, names] of byModule) lines.push(`export { ${names.join(", ")} } from ${JSON.stringify(mod.replace(/\\/g, "/"))};`);
      code = lines.join("\n");
    },
    resolveId(id, importer) {
      if (!code || id !== "@babylonjs/core" || !importer || importer.includes("node_modules")) return null;
      return VIRTUAL;
    },
    load(id) {
      return id === VIRTUAL ? code : null;
    },
  };
}
