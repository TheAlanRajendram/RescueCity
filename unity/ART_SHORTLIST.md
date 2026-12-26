# Rescue City – art shortlist (art-sourcing stream)

**Style family chosen: "cozy stylised PBR".** Rounded, toy-like but fully PBR-textured models (2K base colour /
normal / metal-roughness, baked AO) under a real Poly Haven HDRI sky, with photo-scanned Poly Haven ground materials.
Almost every slot is filled from **one** CC0 source family (Grab3D's procedurally built "Cozy … Kit" sets: same
proportions, palette, bevels and texel density), which is what makes the city read as one game. This is the closest
to "AAA" that free, login-free assets get *coherently*: think Pixar/Fortnite-lite rather than photoreal. A photoreal
look is not achievable with free assets today without mixing styles (Poly Haven hydrant next to a low-poly car looks
worse than an all-stylised set).

Budgets: buildings 18–58k tris, 2K textures (max 2048 import); vehicles 17–47k tris, 2K (emergency) / 1K (traffic);
props 2–30k tris, 1K; characters 12k tris, flat PBR colours; animals 1–11k tris.

Legend: ✅ imported (in `PrefabCatalog.asset`), ◻ candidate not imported, 🔒 needs the user's login.

## Buildings (`building/*`)
| Key | Pick (✅) | Source / licence | Notes |
|---|---|---|---|
| tower | skyscraper, art-deco-skyscraper, office-tower, high-rise-apartment | [Grab3D](https://grab3d.com/models/buildings/) CC0 | 24–39 m footprint, 51–117 m tall. Scale to the CityGen AABB. |
| office | office-building, hotel, department-store, mixed-use-building | Grab3D CC0 | 17–30 m tall. |
| shop | corner-shop, convenience-store, pharmacy, cafe-building | Grab3D CC0 | 12 m lots, 5.7–16 m. |
| house | suburban-family-house, modern-house, bungalow, cottage-house, colonial-house | Grab3D CC0 | 6–10 m tall. |
| warehouse | warehouse, factory | Grab3D CC0 | 44×39 m hall, 49×27 m factory. |
| police | police-station-building, police-station | Grab3D CC0 | small (12–15 m) vs CityGen's 74×42 m lot – scale or place on part of the lot. |
| fire | fire-station-building, fire-station | Grab3D CC0 | 3 engine bays, movable doors. |
| hospital | hospital | Grab3D CC0 | neutral "H" (no red cross – emblem-safe). |
| (alt) | ◻ [Quaternius Downtown City MegaKit](https://quaternius.com/packs/downtowncitymegakit.html) CC0 (itch.io Standard, free) | | Nicer Boston/NYC facades but **modular** (300 pieces) – needs a building generator; good follow-up for the World stream. |
| (alt) | ◻ [Poly Haven modular_urban_apartments_facade / modular_factory_facade](https://polyhaven.com/models) CC0 | | photoreal, 120–175k tris, would clash with the cozy set. |

## Vehicles (`vehicle/*`) – visual only, rig names `Body`, `Wheel_FL/FR/RL/RR`, `Siren_Red/Blue`, `Headlights`, `BrakeLights`, `LadderPivot`, `HoseMount`
| Key | Pick (✅) | Source / licence | Notes |
|---|---|---|---|
| sedan | sedan, taxi, electric-car | Grab3D Cozy Vehicles / Cozy Cars CC0 | real wheels (pivot on axle). |
| hatch | hatchback, compact-car | Grab3D CC0 | |
| van | delivery-van, minivan | Grab3D CC0 | |
| pickup | pickup-truck, suv | Grab3D CC0 | |
| bus | city-bus | Grab3D CC0 | 12.4 m. |
| police | police-car-cozy, police-car | Grab3D Police & Emergency kit CC0 | emissive light bar, no text/badges. |
| firetruck | fire-truck-cozy, fire-truck | Grab3D CC0 | ladder is a separate object → `LadderPivot`. |
| ambulance | ambulance, rescue-van-cozy | Grab3D CC0 | |
| (alt) | ◻ [Quaternius Cars](https://quaternius.com/packs/cars.html) / [Public Transport](https://quaternius.com/packs/publictransport.html) CC0 | | flat low-poly, Google-Drive downloads hit quota limits. |
| (alt) | ◻ [Vuena toy cars](https://github.com/Vuena/free-low-poly-toy-cars-cc0) CC0 | | chunky toys, palette textures. |
| (alt) 🔒 | [Firefighter Pack](https://assetstore.unity.com/packages/3d/props/firefighter-pack-337180) – Asset Store, FREE | Asset Store EULA | 9 fire vehicles + firefighter characters, 256 px textures: lower fidelity than Grab3D, only if we want more variants. |
| ✗ | 7 Emergency And Service Vehicles Collection (Asset Store) | $35 | not free. |

**Honest note:** realistic free emergency vehicles don't exist in usable quality/licence; the Grab3D ones are the best
free match and are consistent with the rest of the city.

## Characters (`character/*`) – Humanoid + Animator `Character.controller` (Speed, Grounded, Jump, InVehicle, Spray, Wave)
| Key | Pick (✅) | Source / licence | Notes |
|---|---|---|---|
| adult | 8 cozy villagers (shopkeeper, teacher, gardener, hiker, grandma, grandpa, mail carrier, baker) | [Grab3D Cozy Villagers](https://grab3d.com/models/characters/) CC0 | static meshes → **auto-rigged** by `CharacterRigger` (17-bone Humanoid). Chibi proportions (big heads, short arms). |
| child | kid, teen | Grab3D CC0 | 1.2 m / ~1.4 m. |
| police | cozy-villager-police-officer | Grab3D CC0 | |
| firefighter | cozy-villager-firefighter | Grab3D CC0 | helmet + turnout coat. |
| paramedic | cozy-villager-doctor | Grab3D CC0 | white coat; no dedicated paramedic uniform exists for free. |
| clips | Idle/Walk/Jog/Sprint/Jump/Driving/Idle_Torch (spray) | [Quaternius Universal Animation Library](https://quaternius.itch.io/universal-animation-library) Standard, CC0 | humanoid, retargeted. Wave is generated (`Wave.anim`). |
| (alt) | ◻ [Quaternius Universal Base Characters](https://quaternius.itch.io/universal-base-characters) CC0 | | proper humanoid rig, semi-realistic, but **underwear-only** base bodies (no clothes in the free Standard version) → not usable for kids without outfits. |
| (alt) | ◻ Grab3D "police-officer", "firefighter", "doctor", "man", "woman", "child" | CC0 | AI-generated (Meshy), 400–800k tris, unrigged → too heavy. |
| ✗ | Poly Molly characters | custom licence ("do not hand out the files") | can't be committed to a repo. |
| 🔒 | [Mixamo](https://www.mixamo.com) (Adobe login) animations: *Waving*, *Driving*, *Jumping*, *Standard Run*, *Walking*, *Fire Hose / Holding* | Mixamo licence (royalty-free in games) | would replace the generated Wave clip and the torch-hold "spray" pose with better motion; download "FBX for Unity, without skin". |
| 🔒 | [Starter Assets – First/Third Person](https://assetstore.unity.com/packages/essentials/starter-assets-thirdperson-updates-in-new-charactercontroller-pa-196526) – Asset Store, FREE | Unity Companion licence | reference third-person controller + humanoid Idle/Walk/Run/Jump clips (useful to the Player stream). |
| MetaHuman-like | — | — | **No free option.** Realistic humans would also clash with the cozy city; not recommended for this style. |

## Animals (`animal/*`)
| Key | Pick (✅) | Source / licence | Notes |
|---|---|---|---|
| cat | animal_cat | [Vuena free-low-poly-animals](https://github.com/Vuena/free-low-poly-animals-cc0) CC0 | 12 clips (idle/walk/run/jump/sit/sleep…). Generic rig. |
| dog | Shiba Inu | [Quaternius Ultimate Animated Animals](https://quaternius.com/packs/ultimateanimatedanimals.html) CC0, mirrored on [poly.pizza](https://poly.pizza/m/y4wdQpg767) | Idle/Walk/Gallop/Jump. Husky also in the pack. |
| bird | owl | Vuena CC0 | idle/walk/fly. No free CC0 pigeon/sparrow found; ◻ Grab3D `low-poly-bird` is AI-made & static. |

## Props (`prop/*`)
| Key | Pick (✅) | Source / licence | Notes |
|---|---|---|---|
| tree | oak, maple, birch | Grab3D Cozy Nature CC0 | 7–8 m, no alpha cards (cheap). ◻ Poly Haven jacaranda/island trees are 0.3–4.7M tris – too heavy. |
| bush | bush, berry-bush | Grab3D CC0 | ◻ Poly Haven shrub_02/03/04 (photoreal, 17–48k). |
| lamp | street-light | Grab3D Urban Street CC0 | 8 m, emissive LED panel child. ◻ Poly Haven street_lamp_01/02 (photoreal). |
| hydrant | fire-hydrant | Grab3D CC0 | ◻ Poly Haven fire_hydrant (86k tris). |
| bench | park-bench | Grab3D CC0 | ◻ Poly Haven modular_street_seating / painted_wooden_bench. |
| container | shipping-container-proz (20 ft) | Grab3D CC0 | CityGen uses 40 ft footprints → scale Z ×2. |
| bin | trash-can, roadside-trash-bin | Grab3D CC0 | ◻ Poly Haven metal_trash_can. |
| planter | street-planter | Grab3D CC0 | ◻ Poly Haven planter_box_01..03. |
| fountain | fountain | Grab3D CC0 | water is a separate child for a water shader. |
| playground | play-tower, playground-slide, climbing-frame, swing-set | Grab3D CC0 | swings are separate children. |
| crane | construction-crane (×2.5 catalog scale) | Grab3D CC0 | game-scale tower crane, upper part rotates. |
| trafficlight | traffic-light | Grab3D CC0 | lens_red/yellow/green children with own emissive materials. |
| busstop | bus-stop-shelter | Grab3D CC0 | |

## Environment (not catalog slots; picked up by World / Look streams by path)
| Asset | Source / licence | Where |
|---|---|---|
| HDRI clear day `kloofendal_48d_partly_cloudy_puresky` 4K | [Poly Haven](https://polyhaven.com/a/kloofendal_48d_partly_cloudy_puresky) CC0 | `Art/Materials/Sky/Sky_ClearDay.mat` (Skybox/Panoramic) |
| HDRI sunset `qwantani_sunset_puresky` 2K | [Poly Haven](https://polyhaven.com/a/qwantani_sunset_puresky) CC0 | `Art/Materials/Sky/Sky_Sunset.mat` |
| asphalt_02 (2K), concrete_pavement (2K), red_brick_03, white_plaster_02, roof_tiles_14 (1K), leafy_grass (2K), coast_sand_01, park_dirt (1K) | Poly Haven CC0 | `Art/Materials/Ground/*.mat` (URP Lit, mask map = swizzled ARM) |
| Water normal | generated (tileable sine sum) | `Art/Textures/Water_Normal.png`, `Art/Materials/Ground/Water.mat` |

## 🔒 One batch for the user (all optional upgrades – every slot already has CC0 art)
1. **Asset Store (Unity sign-in, free):** [Starter Assets – First Person + Third Person](https://assetstore.unity.com/packages/essentials/starter-assets-thirdperson-updates-in-new-charactercontroller-pa-196526) (Player stream reference controller + clips); optionally [Firefighter Pack](https://assetstore.unity.com/packages/3d/props/firefighter-pack-337180) (extra fire vehicles/crew).
2. **Mixamo (Adobe login):** animations *Waving*, *Driving*, *Jumping*, *Running*, *Walking*, one "holding hose/aiming forward" pose, FBX for Unity, without skin, 30 fps → drop into `Assets/ThirdParty/Mixamo/` and map in `AnimationLibrary.CharacterController()`.
3. **Unity CLI plugin needing approval:** `unity plugin install assetlibrary` (Asset Store search/import from the CLI with the user's sign-in) – needed for step 1 to be scripted. Optional: `unity plugin install ai` (beta generative assets) – not used.
4. Nothing from Sketchfab is needed; the best CC-BY candidate seen (Joopeli "Firetruck Model LowPoly (Free)") is lower quality than the CC0 Grab3D trucks.
