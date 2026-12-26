import type { AbstractMesh } from "@babylonjs/core";

/** Lets entities register dynamic shadow casters without depending on the environment module. */
export const ShadowHooks = {
  add: (_m: AbstractMesh) => {},
  remove: (_m: AbstractMesh) => {},
};
