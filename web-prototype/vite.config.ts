import { defineConfig } from "vitest/config";
import { babylonSlim } from "./scripts/vite-babylon-slim.ts";

// Production build notes (see README/deploy):
// - Babylon is imported from the package root in our sources; `babylonSlim` rewrites that to deep,
//   tree-shakeable imports at build time (set RC_FULL_BABYLON=1 to disable).
// - Babylon goes into its own long-cacheable `babylon-[hash].js` chunk so game-code updates don't
//   invalidate the (much larger) engine download.
// - Serve with gzip or brotli enabled (most static hosts do this automatically) – JS compresses ~4×.
export default defineConfig({
  base: "./",
  plugins: [babylonSlim({ srcDir: "src", enabled: !process.env.RC_FULL_BABYLON })],
  build: {
    target: "es2022",
    chunkSizeWarningLimit: 3000,
    rolldownOptions: {
      output: {
        codeSplitting: {
          groups: [
            // Lazily loaded parts (shaders, WebGPU engine – see src/main.ts) are left to automatic chunking.
            { name: "babylon", test: /node_modules[\\/]@babylonjs[\\/](?!core[\\/](Shaders(WGSL)?[\\/]|Engines[\\/](webgpuEngine|thinWebGPUEngine|WebGPU[\\/])))/ },
          ],
        },
      },
    },
  },
  test: {
    include: ["tests/**/*.test.ts"],
    environment: "node",
  },
});
