# Third-party assets

Every third-party asset used in the game is listed here with its source and licence.
Raw packs live in `unity/RescueCity/Assets/ThirdParty/<Source>/<Pack>/` and are committed via Git LFS (~210 MB).
To re-get or update them run `powershell -File tools/fetch-assets.ps1` (no logins; SHA-256s in
`tools/fetch-assets.lock.json`), then in Unity **Rescue City ▸ Art ▸ Rebuild Art Library**
(`RescueCity.Art.EditorTools.ArtLibraryBuilder.BuildAll`). Note: the builder extracts the textures of every Grab3D
`.glb` into a `Textures/<model>/` folder next to it and rewrites the `.glb` without embedded images (so their hashes
differ from the lock file, which records the downloaded originals).

| Asset | Source | Licence | Used for | Get it |
|---|---|---|---|---|
| Grab3D Cozy kits: Downtown City, Buildings, Homes Around the World, Cafe & Bakery, Police & Emergency Services, Vehicles, Cars, Nature, Plants, Urban Street, Gas Station & Roadside, Houses & Village, Playground & Gym, Toys, Construction, Villagers (73 models) | https://grab3d.com (per-model pages, e.g. https://grab3d.com/models/vehicles/fire-truck-cozy/) | CC0 1.0 (`ThirdParty/Grab3D/LICENSE.txt`, per-model `*.manifest.json`) | all buildings, vehicles, props, trees, bushes and people in `PrefabCatalog` | `tools/fetch-assets.ps1 -Only Grab3D` (direct `/dl/<slug>/<slug>.glb`, size-checked against the manifest) |
| Poly Haven HDRIs `kloofendal_48d_partly_cloudy_puresky` (4K), `qwantani_sunset_puresky` (2K) | https://polyhaven.com/hdris | CC0 1.0 | skyboxes `Art/Materials/Sky/*` | `tools/fetch-assets.ps1 -Only PolyHaven` (API, MD5-checked) |
| Poly Haven textures `asphalt_02`, `concrete_pavement`, `red_brick_03`, `white_plaster_02`, `roof_tiles_14`, `leafy_grass`, `coast_sand_01`, `park_dirt` (diffuse, GL normal, ARM) | https://polyhaven.com/textures | CC0 1.0 | ground/facade materials `Art/Materials/Ground/*` | `tools/fetch-assets.ps1 -Only PolyHaven` |
| Vuena "Free Low-Poly Animals" – cat, owl (+ textures) | https://github.com/Vuena/free-low-poly-animals-cc0 | CC0 1.0 (`ThirdParty/Vuena/LowPolyAnimals/LICENSE.txt`) | `animal/cat`, `animal/bird` | `tools/fetch-assets.ps1 -Only Vuena` |
| Quaternius Ultimate Animated Animals – Shiba Inu | https://quaternius.com/packs/ultimateanimatedanimals.html (mirror https://poly.pizza/m/y4wdQpg767) | CC0 1.0 | `animal/dog` | `tools/fetch-assets.ps1 -Only Quaternius` |
| Quaternius Universal Animation Library (Standard) – `UAL1_Standard.fbx` | https://quaternius.itch.io/universal-animation-library | CC0 1.0 (`ThirdParty/Quaternius/UniversalAnimationLibrary/License.txt`) | humanoid clips of `Art/Animation/Character.controller` | `tools/fetch-assets.ps1 -Only Quaternius` (itch.io free download, no account) |

Generated in-house (no third-party content): auto-rig meshes/avatars `Art/Characters/Generated/*`, `Art/Animation/Wave.anim`,
`Art/Textures/Water_Normal.png`.

Unity packages (URP, Input System, Cinemachine, AI Navigation, VFX Graph, Test Framework, Pipeline, glTFast `com.unity.cloud.gltfast` for `.glb` import) come from the Unity registry via `Packages/manifest.json`.

