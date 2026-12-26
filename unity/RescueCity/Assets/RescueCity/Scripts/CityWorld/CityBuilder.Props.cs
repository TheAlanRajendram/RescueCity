using System.Collections.Generic;
using RescueCity.Contracts;
using RescueCity.Core;
using RescueCity.World;
using UnityEngine;

namespace RescueCity.CityWorld
{
    public static partial class CityBuilder
    {
        /// <summary>Procedural fallback meshes for instanced props (palette uvs, origin at the base, +z forward).</summary>
        static class PropMeshes
        {
            static readonly Dictionary<(Ctx, string), Mesh> Cache = new Dictionary<(Ctx, string), Mesh>();

            static Mesh Get(Ctx ctx, string name, System.Action<MeshAccumulator, Palette> build)
            {
                if (Cache.TryGetValue((ctx, name), out var m) && m) return m;
                var acc = new MeshAccumulator();
                build(acc, ctx.palette);
                m = acc.ToSingleMesh(name);
                ctx.result.meshes.Add(m);
                Cache[(ctx, name)] = m;
                return m;
            }

            public static void Release(Ctx ctx)
            {
                var keys = new List<(Ctx, string)>();
                foreach (var k in Cache.Keys)
                    if (k.Item1 == ctx) keys.Add(k);
                foreach (var k in keys) Cache.Remove(k);
            }

            public static Mesh LampBody(Ctx ctx) => Get(ctx, "lamp-body", (a, p) =>
            {
                var metal = p.UV("#4a5157");
                Shapes.Cylinder(a, null, Vector3.zero, 0.17f, 0.12f, 0.6f, 8, metal);
                Shapes.Cylinder(a, null, Vector3.zero, 0.09f, 0.065f, 7.0f, 8, metal);
                Shapes.Box(a, null, new Vector3(0, 6.93f, 0.75f), new Vector3(0.08f, 0.08f, 1.5f), metal);
                Shapes.Box(a, null, new Vector3(0, 6.6f, 0.32f), new Vector3(0.05f, 0.6f, 0.05f), metal, Matrix4x4.TRS(new Vector3(0, 6.6f, 0.32f), Quaternion.Euler(-45, 0, 0), Vector3.one) * Matrix4x4.Translate(-new Vector3(0, 6.6f, 0.32f)));
                Shapes.Box(a, null, new Vector3(0, 6.87f, 1.55f), new Vector3(0.44f, 0.16f, 0.86f), p.UV("#3a4045"));
            });

            public static Mesh LampHead(Ctx ctx) => Get(ctx, "lamp-head", (a, p) =>
                Shapes.Box(a, null, new Vector3(0, 6.78f, 1.55f), new Vector3(0.34f, 0.03f, 0.7f), p.UV("#ffffff")));

            public static Mesh Hydrant(Ctx ctx) => Get(ctx, "hydrant", (a, p) =>
            {
                var red = p.UV("#d62d20");
                var chrome = p.UV("#c9ccd0");
                Shapes.Cylinder(a, null, Vector3.zero, 0.21f, 0.21f, 0.06f, 10, red);
                Shapes.Cylinder(a, null, new Vector3(0, 0.06f, 0), 0.15f, 0.14f, 0.62f, 10, red);
                Shapes.Cylinder(a, null, new Vector3(0, 0.66f, 0), 0.18f, 0.18f, 0.05f, 10, red);
                Shapes.Cylinder(a, null, new Vector3(0, 0.71f, 0), 0.15f, 0.05f, 0.13f, 10, red);
                Shapes.Cylinder(a, null, new Vector3(0, 0.84f, 0), 0.04f, 0.04f, 0.06f, 6, chrome);
                var side = Quaternion.Euler(0, 0, 90);
                Shapes.Cylinder(a, null, Vector3.zero, 0.055f, 0.055f, 0.36f, 8, chrome, true, true, Matrix4x4.TRS(new Vector3(0.18f, 0.45f, 0), side, Vector3.one));
                Shapes.Cylinder(a, null, Vector3.zero, 0.075f, 0.075f, 0.12f, 8, chrome, true, true, Matrix4x4.TRS(new Vector3(0, 0.42f, 0.12f), Quaternion.Euler(90, 0, 0), Vector3.one));
            });

            public static Mesh Bench(Ctx ctx) => Get(ctx, "bench", (a, p) =>
            {
                var wood = p.UV("#9a6a3e");
                var metal = p.UV("#3b4046");
                foreach (float sx in new[] { -0.78f, 0.78f })
                {
                    Shapes.Box(a, null, new Vector3(sx, 0.23f, 0), new Vector3(0.06f, 0.46f, 0.46f), metal);
                    Shapes.Box(a, null, new Vector3(sx, 0.7f, -0.24f), new Vector3(0.05f, 0.5f, 0.05f), metal);
                }
                for (int k = -1; k <= 1; k++) Shapes.Box(a, null, new Vector3(0, 0.48f, k * 0.15f), new Vector3(1.8f, 0.04f, 0.13f), wood);
                Shapes.Box(a, null, new Vector3(0, 0.66f, -0.25f), new Vector3(1.8f, 0.12f, 0.035f), wood);
                Shapes.Box(a, null, new Vector3(0, 0.84f, -0.26f), new Vector3(1.8f, 0.12f, 0.035f), wood);
            });

            static readonly string[] LeafColors = { "#4f9a3a", "#3f8a35", "#6aae3e", "#2f7a3a", "#88b83c" };
            public const int LeafVariants = 3;

            public static Mesh Bush(Ctx ctx, int color) => Get(ctx, "bush" + color, (a, p) =>
            {
                var uv = p.UV(LeafColors[color % LeafColors.Length]);
                Shapes.Blob(a, null, new Vector3(0, 0.45f, 0), new Vector3(1f, 0.75f, 1f), 1, 7, 0.18f, uv);
                Shapes.Blob(a, null, new Vector3(0.5f, 0.35f, 0.3f), new Vector3(0.6f, 0.5f, 0.6f), 1, 8, 0.2f, uv);
            });

            /// <summary>Whole tree (trunk + crown) in palette colours; one mesh per kind and leaf colour.</summary>
            public static Mesh Tree(Ctx ctx, int kind, int color) => Get(ctx, $"tree{kind}-{color}", (a, p) =>
            {
                Shapes.Cylinder(a, null, Vector3.zero, 0.25f, 0.15f, kind == 1 ? 2.4f : 3.6f, 7, p.UV("#6b4a32"));
                var uv = kind == 1 ? p.UV(color == 0 ? "#2e6b35" : color == 1 ? "#2a5f33" : "#357a3c") : p.UV(LeafColors[color % LeafColors.Length]);
                switch (kind)
                {
                    case 0:
                        Shapes.Blob(a, null, new Vector3(0, 5.0f, 0), new Vector3(2.5f, 2.3f, 2.5f), 2, 11, 0.12f, uv);
                        Shapes.Blob(a, null, new Vector3(1.3f, 4.3f, 0.7f), new Vector3(1.6f, 1.4f, 1.6f), 1, 12, 0.15f, uv);
                        Shapes.Blob(a, null, new Vector3(-1.1f, 4.5f, -0.9f), new Vector3(1.5f, 1.4f, 1.5f), 1, 13, 0.15f, uv);
                        Shapes.Blob(a, null, new Vector3(0.2f, 6.4f, -0.3f), new Vector3(1.4f, 1.2f, 1.4f), 1, 14, 0.15f, uv);
                        break;
                    case 1:
                        Shapes.Cylinder(a, null, new Vector3(0, 1.8f, 0), 2.2f, 0.4f, 2.8f, 9, uv, true, true);
                        Shapes.Cylinder(a, null, new Vector3(0, 3.6f, 0), 1.75f, 0.3f, 2.6f, 9, uv, true, true);
                        Shapes.Cylinder(a, null, new Vector3(0, 5.3f, 0), 1.25f, 0f, 2.6f, 9, uv, false, true);
                        break;
                    default:
                        Shapes.Blob(a, null, new Vector3(0, 4.3f, 0), new Vector3(2.9f, 1.9f, 2.9f), 2, 21, 0.12f, uv);
                        Shapes.Blob(a, null, new Vector3(1.5f, 4.9f, 0.6f), new Vector3(1.7f, 1.4f, 1.7f), 1, 22, 0.15f, uv);
                        Shapes.Blob(a, null, new Vector3(-1.3f, 4.8f, -0.9f), new Vector3(1.6f, 1.3f, 1.6f), 1, 23, 0.15f, uv);
                        break;
                }
            });

            public static Mesh Container(Ctx ctx) => Get(ctx, "container", (a, p) =>
            {
                a.Box(null, new Vector3(-6.1f, 0, -1.25f), new Vector3(6.1f, 2.6f, 1.25f), 2f);
            });

            public static Mesh Bin(Ctx ctx) => Get(ctx, "bin", (a, p) =>
            {
                Shapes.Cylinder(a, null, Vector3.zero, 0.27f, 0.3f, 0.92f, 10, p.UV("#3d6b4f"));
                Shapes.Cylinder(a, null, new Vector3(0, 0.92f, 0), 0.32f, 0.28f, 0.08f, 10, p.UV("#2c3135"));
            });

            public static Mesh Planter(Ctx ctx) => Get(ctx, "planter", (a, p) =>
            {
                Shapes.Box(a, null, new Vector3(0, 0.28f, 0), new Vector3(1.7f, 0.56f, 1.0f), p.UV("#bdb7ab"));
                Shapes.Box(a, null, new Vector3(0, 0.56f, 0), new Vector3(1.55f, 0.02f, 0.85f), p.UV("#5a4330"));
                var green = p.UV("#4c8f3a");
                Shapes.Blob(a, null, new Vector3(-0.35f, 0.7f, 0), new Vector3(0.5f, 0.32f, 0.4f), 1, 31, 0.2f, green);
                Shapes.Blob(a, null, new Vector3(0.4f, 0.68f, 0.05f), new Vector3(0.45f, 0.3f, 0.38f), 1, 32, 0.2f, green);
                string[] flowers = { "#ff7aa8", "#ffd84a", "#ffffff", "#c58cff" };
                for (int k = 0; k < 6; k++)
                    Shapes.Blob(a, null, new Vector3(-0.6f + k * 0.24f, 0.9f + (k % 2) * 0.05f, (k % 3 - 1) * 0.18f), Vector3.one * 0.08f, 0, 40 + k, 0.1f, p.UV(flowers[k % 4]));
            });

            public static Mesh Bollard(Ctx ctx) => Get(ctx, "bollard", (a, p) =>
            {
                Shapes.Cylinder(a, null, Vector3.zero, 0.17f, 0.15f, 0.62f, 10, p.UV("#2f3337"));
                Shapes.Cylinder(a, null, new Vector3(0, 0.62f, 0), 0.22f, 0.14f, 0.12f, 10, p.UV("#2f3337"));
                Shapes.Cylinder(a, null, new Vector3(0, 0.45f, 0), 0.155f, 0.155f, 0.08f, 10, p.UV("#f0c419"), false);
            });

            const float MastX = 5.2f, HeadY = 4.9f, PoleHeadY = 3.0f, PoleHeadZ = 0.3f;
            static readonly float[] LampDy = { 0.36f, 0f, -0.36f };

            public static Mesh SignalBody(Ctx ctx) => Get(ctx, "signal-body", (a, p) =>
            {
                var dark = p.UV("#2a2d30");
                var yellow = p.UV("#e8b923");
                Shapes.Cylinder(a, null, Vector3.zero, 0.16f, 0.12f, 0.5f, 8, dark);
                Shapes.Cylinder(a, null, Vector3.zero, 0.1f, 0.09f, 5.7f, 8, dark);
                Shapes.Box(a, null, new Vector3(MastX * 0.5f + 0.05f, 5.55f, 0), new Vector3(MastX + 0.4f, 0.13f, 0.13f), dark);
                Shapes.Box(a, null, new Vector3(MastX, 5.45f - 0.08f, 0), new Vector3(0.05f, 0.25f, 0.05f), dark);
                foreach (var (hx, hy, hz) in new[] { (MastX, HeadY, 0f), (0f, PoleHeadY, PoleHeadZ) })
                {
                    Shapes.Box(a, null, new Vector3(hx, hy, hz), new Vector3(0.42f, 1.14f, 0.3f), yellow);
                    Shapes.Box(a, null, new Vector3(hx, hy, hz - 0.17f), new Vector3(0.68f, 1.38f, 0.03f), dark);
                    foreach (var dy in LampDy)
                        Shapes.Box(a, null, new Vector3(hx, hy + dy + 0.15f, hz + 0.26f), new Vector3(0.3f, 0.03f, 0.22f), dark);
                }
            });

            public static Mesh SignalLamp(Ctx ctx, int color) => Get(ctx, "signal-lamp" + color, (a, p) =>
            {
                var uv = p.UV("#ffffff");
                foreach (var (hx, hy, hz) in new[] { (MastX, HeadY, 0f), (0f, PoleHeadY, PoleHeadZ) })
                    Shapes.Cylinder(a, null, Vector3.zero, 0.13f, 0.13f, 0.04f, 12, uv, true, false,
                        Matrix4x4.TRS(new Vector3(hx, hy + LampDy[color], hz + 0.14f), Quaternion.Euler(90, 0, 0), Vector3.one));
            });
        }

        // ------------------------------------------------------------------ catalog props

        sealed class PrefabPart
        {
            public Mesh mesh;
            public int submesh;
            public Material material;
            public Matrix4x4 local;
        }

        static readonly Dictionary<(Ctx, string), List<List<PrefabPart>>> CatalogPartsCache = new Dictionary<(Ctx, string), List<List<PrefabPart>>>();

        /// <summary>Meshes of a catalog prefab (LOD0) for instanced drawing, or null when the slot is empty.</summary>
        static List<PrefabPart> CatalogParts(Ctx ctx, string key, int variant)
        {
            if (!ctx.HasCatalog(key)) return null;
            if (!CatalogPartsCache.TryGetValue((ctx, key), out var variants))
            {
                variants = new List<List<PrefabPart>>();
                var entry = ctx.catalog.Find(key);
                foreach (var prefab in entry.prefabs)
                {
                    if (!prefab) continue;
                    var parts = new List<PrefabPart>();
                    var rootInv = Matrix4x4.Scale(Vector3.one * entry.scale) * prefab.transform.worldToLocalMatrix;
                    IEnumerable<Renderer> renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
                    var lod = prefab.GetComponentInChildren<LODGroup>();
                    if (lod && lod.GetLODs().Length > 0) renderers = lod.GetLODs()[0].renderers;
                    foreach (var r in renderers)
                    {
                        var mf = r ? r.GetComponent<MeshFilter>() : null;
                        if (!mf || !mf.sharedMesh) continue;
                        var mats = r.sharedMaterials;
                        for (int s = 0; s < mf.sharedMesh.subMeshCount && s < mats.Length; s++)
                        {
                            if (!mats[s]) continue;
                            var inst = new Material(mats[s]) { enableInstancing = true, name = mats[s].name + " (instanced)" };
                            ctx.mf.Created.Add(inst);
                            parts.Add(new PrefabPart { mesh = mf.sharedMesh, submesh = s, material = inst, local = rootInv * r.transform.localToWorldMatrix });
                        }
                    }
                    variants.Add(parts);
                }
                CatalogPartsCache[(ctx, key)] = variants;
            }
            if (variants.Count == 0) return null;
            return variants[Mathf.Abs(variant) % variants.Count];
        }

        /// <summary>Length along x of the first catalog prefab for a key (null when the slot is empty).</summary>
        static float? CatalogPropLength(Ctx ctx, string key)
        {
            var parts = CatalogParts(ctx, key, 0);
            if (parts == null || parts.Count == 0) return null;
            float min = float.MaxValue, max = float.MinValue;
            foreach (var p in parts)
            {
                var mb = p.mesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    float x = p.local.MultiplyPoint3x4(corner).x;
                    min = Mathf.Min(min, x);
                    max = Mathf.Max(max, x);
                }
            }
            return max - min;
        }

        /// <summary>Adds an instanced catalog prop; returns false if the slot is empty.</summary>
        static bool AddCatalogProp(Ctx ctx, string key, int variant, Vector3 pos, float yaw, float scale, float maxDist, bool shadows)
        {
            var parts = CatalogParts(ctx, key, variant);
            if (parts == null) return false;
            var m = Matrix4x4.TRS(pos, Quaternion.Euler(0, yaw * Mathf.Rad2Deg, 0), Vector3.one * scale);
            foreach (var p in parts) ctx.instances.Add(p.mesh, p.material, m * p.local, maxDist, shadows, -1, p.submesh);
            return true;
        }

        /// <summary>Instantiates a catalog prefab as a GameObject for hero props (fountain, playground, cranes).</summary>
        static bool SpawnCatalogObject(Ctx ctx, string key, Vector3 pos, float yaw, Transform parent)
        {
            if (!ctx.HasCatalog(key)) return false;
            var go = ctx.catalog.Instantiate(key, pos, Quaternion.Euler(0, yaw * Mathf.Rad2Deg, 0), parent);
            if (!go) return false;
            SetLayerRecursive(go, Layers.Prop);
            return true;
        }

        static void SetLayerRecursive(GameObject go, int layer)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        // ------------------------------------------------------------------ props

        static bool InPond(City city, float x, float z, float margin)
        {
            var b = CityGen.BlockAt(city, x, z);
            if (b == null || !b.hasPond) return false;
            return MathUtil.Dist(x, z, b.pond.x, b.pond.z) < b.pond.r + margin;
        }

        static void BuildProps(Ctx ctx)
        {
            var city = ctx.city;
            var rng = new Rng(city.seed + 199);
            float ds = ctx.opt.propDistanceScale;
            var heroParent = new GameObject("HeroProps").transform;
            heroParent.SetParent(ctx.root, false);

            // Trees.
            foreach (var t in city.trees)
            {
                float rot = rng.Range(0, Mathf.PI * 2f);
                int leaf = rng.Int(0, 4);
                var pos = V(t.x, ctx.Ground(t.x, t.z), t.z);
                if (AddCatalogProp(ctx, CatalogKeys.PropTree, t.kind, pos, rot, t.s, 1100f * ds, true)) continue;
                ctx.instances.Add(PropMeshes.Tree(ctx, t.kind, leaf % PropMeshes.LeafVariants), ctx.foliage, pos.x, pos.y, pos.z, rot, t.s, 1100f * ds, true);
            }

            foreach (var p in city.props)
            {
                float y = ctx.Ground(p.x, p.z);
                var pos = V(p.x, y, p.z);
                switch (p.kind)
                {
                    case PropKind.Lamp:
                        ctx.lampLights.Add(pos + WorldMath.HeadingToRotation(p.rot) * new Vector3(0, 6.7f, 1.55f));
                        if (AddCatalogProp(ctx, CatalogKeys.PropLamp, 0, pos, p.rot, 1f, 500f * ds, true)) break;
                        ctx.instances.Add(PropMeshes.LampBody(ctx), ctx.palInst, p.x, y, p.z, p.rot, 1f, 500f * ds, true);
                        ctx.instances.Add(PropMeshes.LampHead(ctx), ctx.lampGlow, p.x, y, p.z, p.rot, 1f, 900f * ds, false);
                        break;
                    case PropKind.Hydrant:
                        if (AddCatalogProp(ctx, CatalogKeys.PropHydrant, 0, pos, p.rot, 1f, 200f * ds, true)) break;
                        ctx.instances.Add(PropMeshes.Hydrant(ctx), ctx.palInst, p.x, y, p.z, p.rot, 1f, 200f * ds, true);
                        break;
                    case PropKind.Bench:
                        if (InPond(city, p.x, p.z, 1.5f)) break;
                        if (AddCatalogProp(ctx, CatalogKeys.PropBench, 0, pos, p.rot, 1f, 220f * ds, true)) break;
                        ctx.instances.Add(PropMeshes.Bench(ctx), ctx.palInst, p.x, y, p.z, p.rot, 1f, 220f * ds, true);
                        break;
                    case PropKind.Bush:
                    {
                        float rot = rng.Range(0, 6.28f), s = rng.Range(0.8f, 1.4f);
                        if (AddCatalogProp(ctx, CatalogKeys.PropBush, 0, pos, rot, s, 320f * ds, true)) break;
                        ctx.instances.Add(PropMeshes.Bush(ctx, rng.Int(0, PropMeshes.LeafVariants - 1)), ctx.foliage, p.x, y, p.z, rot, s, 320f * ds, true);
                        break;
                    }
                    case PropKind.Container:
                        for (int s = 0; s < Mathf.Max(1, p.stack); s++)
                        {
                            var cpos = V(p.x, y + s * 2.6f, p.z);
                            // Data containers are 40 ft (12.2 m); a 20 ft catalog box is placed twice end to end.
                            if (CatalogPropLength(ctx, CatalogKeys.PropContainer) is float clen && clen > 1f)
                            {
                                int n = Mathf.Max(1, Mathf.RoundToInt(12.2f / clen));
                                for (int k = 0; k < n; k++)
                                    AddCatalogProp(ctx, CatalogKeys.PropContainer, p.color + s + k, cpos + Vector3.right * ((k + 0.5f) * 12.2f / n - 6.1f), 0f, 1f, 1100f * ds, true);
                                continue;
                            }
                            ctx.instances.Add(PropMeshes.Container(ctx), ctx.containers[(p.color + s) % ctx.containers.Count], p.x, cpos.y, p.z, 0f, 1f, 1100f * ds, true);
                        }
                        break;
                }
            }

            foreach (var d in city.decor)
            {
                float y = ctx.Ground(d.x, d.z);
                var pos = V(d.x, y, d.z);
                switch (d.kind)
                {
                    case DecorKind.Bin:
                        if (AddCatalogProp(ctx, CatalogKeys.PropBin, 0, pos, d.rot, 1f, 200f * ds, true)) break;
                        ctx.instances.Add(PropMeshes.Bin(ctx), ctx.palInst, d.x, y, d.z, d.rot, 1f, 200f * ds, true);
                        break;
                    case DecorKind.Planter:
                        if (AddCatalogProp(ctx, CatalogKeys.PropPlanter, 0, pos, d.rot, 1f, 240f * ds, true)) break;
                        ctx.instances.Add(PropMeshes.Planter(ctx), ctx.palInst, d.x, y, d.z, d.rot, 1f, 240f * ds, true);
                        break;
                    case DecorKind.Fountain:
                        if (!SpawnCatalogObject(ctx, CatalogKeys.PropFountain, pos, d.rot, heroParent)) Fountain(ctx, d.x, y, d.z);
                        break;
                    case DecorKind.Playground:
                        if (!SpawnCatalogObject(ctx, CatalogKeys.PropPlayground, pos, d.rot, heroParent)) Playground(ctx, d.x, y, d.z, d.rot);
                        break;
                    case DecorKind.Crane:
                        if (!SpawnCatalogObject(ctx, CatalogKeys.PropCrane, V(d.x, 0, d.z), 0f, heroParent)) Crane(ctx, d.x, d.z);
                        break;
                }
            }
            // A cargo ship moored between the first two cranes.
            var cranes = city.decor.FindAll(d => d.kind == DecorKind.Crane);
            if (cranes.Count >= 2)
            {
                cranes.Sort((a, b) => a.x.CompareTo(b.x));
                Ship(ctx, (cranes[0].x + cranes[1].x) / 2f, CityGen.WATER_Z - 14f);
            }
            PropMeshes.Release(ctx);
            CatalogPartsCache.Clear();
        }

        static void Ship(Ctx ctx, float x, float z)
        {
            var a = StaticAt(ctx, x, CityGen.CITY_MIN + 1f);
            var hull = ctx.palette.UV("#24466b");
            var red = ctx.palette.UV("#b03a2e");
            var deck = ctx.palette.UV("#6b6f73");
            var white = ctx.palette.UV("#f2f2ee");
            var glass = ctx.palette.UV("#2c3e50");
            const float len = 120f, beam = 22f, wl = CityLayout.SeaLevel;
            float bottom = wl - 2.5f, deckY = wl + 8f;
            float sx = x - len / 2f, bowX = x + len / 2f, bowTip = bowX + 14f;
            // Midship box (red below the waterline stripe, blue above) and a pointed bow.
            a.BoxFlat(ctx.pal, V(sx, bottom, z - beam / 2), V(bowX, wl + 0.8f, z + beam / 2), red, 8);
            a.BoxFlat(ctx.pal, V(sx, wl + 0.8f, z - beam / 2), V(bowX, deckY, z + beam / 2), hull, 4 | 8 | 1);
            a.FloorRectFlat(ctx.pal, sx, z - beam / 2, bowX, z + beam / 2, deckY, deck);
            var p0 = V(bowX, 0, z - beam / 2);
            var p1 = V(bowTip, 0, z);
            var p2 = V(bowX, 0, z + beam / 2);
            a.WallFacingFlat(ctx.pal, p0, p1, bottom, deckY + 1.2f, V(1, 0, -1), hull);
            a.WallFacingFlat(ctx.pal, p1, p2, bottom, deckY + 1.2f, V(1, 0, 1), hull);
            a.TriUpFlat(ctx.pal, V(bowX, deckY + 1.2f, z - beam / 2), V(bowTip, deckY + 1.2f, z), V(bowX, deckY + 1.2f, z + beam / 2), deck);
            a.WallFacingFlat(ctx.pal, V(bowX, 0, z - beam / 2), V(bowX, 0, z + beam / 2), deckY, deckY + 1.2f, Vector3.left, hull);
            // Bridge house at the stern with a window band and a funnel.
            a.BoxFlat(ctx.pal, V(sx + 3f, deckY, z - 9f), V(sx + 17f, deckY + 14f, z + 9f), white, 8);
            a.BoxFlat(ctx.pal, V(sx + 2.9f, deckY + 11f, z - 9.1f), V(sx + 17.1f, deckY + 12.6f, z + 9.1f), glass, 8 | 4);
            a.BoxFlat(ctx.pal, V(sx + 16f, deckY + 13f, z - 11f), V(sx + 18f, deckY + 13.6f, z + 11f), white);
            Shapes.Cylinder(a, ctx.pal, V(sx + 7f, deckY + 14f, z), 2.2f, 2f, 6f, 12, red);
            Shapes.Cylinder(a, ctx.pal, V(sx + 7f, deckY + 19.2f, z), 2.05f, 2.05f, 0.8f, 12, ctx.palette.UV("#1d1f21"));
            // Containers on deck (instanced, shared with the harbour stacks).
            var cont = PropMeshes.Container(ctx);
            int ci = 0;
            for (float cx = sx + 26f; cx < bowX - 6f; cx += 13f)
            for (int row = -3; row <= 3; row++)
            {
                int stack = 1 + (int)(Noise.Hash((int)cx, row, 7) * 3f);
                for (int s = 0; s < stack; s++, ci++)
                    ctx.instances.Add(cont, ctx.containers[(ci * 7 + row + 11) % ctx.containers.Count], cx, deckY + s * 2.6f, z + row * 2.6f, 0f, 1f, 1500f, true);
            }
        }

        // ------------------------------------------------------------------ hero props (merged into chunk meshes)

        static MeshAccumulator StaticAt(Ctx ctx, float x, float z)
        {
            var (ci, cj) = ctx.ChunkAt(x, z);
            return ctx.buildings[ci, cj];
        }

        static void Fountain(Ctx ctx, float x, float y, float z)
        {
            var a = StaticAt(ctx, x, z);
            var stone = ctx.palette.UV("#d4cdbd");
            var dark = ctx.palette.UV("#b5ad9b");
            const int seg = 28;
            const float r = 3.2f, wall = 0.35f, h = 0.55f;
            for (int s = 0; s < seg; s++)
            {
                float a0 = s * Mathf.PI * 2f / seg, a1 = (s + 1) * Mathf.PI * 2f / seg;
                var d0 = V(Mathf.Sin(a0), 0, Mathf.Cos(a0));
                var d1 = V(Mathf.Sin(a1), 0, Mathf.Cos(a1));
                var c = V(x, 0, z);
                a.WallFacingFlat(ctx.pal, c + d0 * r, c + d1 * r, y, y + h, d0 + d1, stone);
                a.WallFacingFlat(ctx.pal, c + d0 * (r - wall), c + d1 * (r - wall), y + 0.35f, y + h, -(d0 + d1), dark);
                a.QuadUp(ctx.curb, c + d0 * (r - wall) + Vector3.up * (y + h), c + d0 * r + Vector3.up * (y + h), c + d1 * r + Vector3.up * (y + h), c + d1 * (r - wall) + Vector3.up * (y + h), 2f);
                a.TriUp(ctx.pond, V(x, y + 0.38f, z), c + d0 * (r - wall) + Vector3.up * (y + 0.38f), c + d1 * (r - wall) + Vector3.up * (y + 0.38f), 1f);
            }
            Shapes.Cylinder(a, ctx.pal, V(x, y + 0.38f, z), 0.4f, 0.32f, 1.3f, 12, stone);
            Shapes.Cylinder(a, ctx.pal, V(x, y + 1.6f, z), 0.3f, 1.35f, 0.3f, 16, stone, false, true);
            Shapes.Cylinder(a, ctx.pal, V(x, y + 1.9f, z), 1.35f, 1.35f, 0.08f, 16, stone, false);
            var top = V(x, y + 1.9f, z);
            for (int s = 0; s < 16; s++)
            {
                float a0 = s * Mathf.PI * 2f / 16, a1 = (s + 1) * Mathf.PI * 2f / 16;
                a.TriUp(ctx.pond, top + V(0, 0.05f, 0), top + V(Mathf.Sin(a0) * 1.25f, 0.05f, Mathf.Cos(a0) * 1.25f), top + V(Mathf.Sin(a1) * 1.25f, 0.05f, Mathf.Cos(a1) * 1.25f), 1f);
            }
            Shapes.Cylinder(a, ctx.pal, V(x, y + 1.9f, z), 0.16f, 0.12f, 0.9f, 10, stone);
            Shapes.Cylinder(a, ctx.pal, V(x, y + 2.8f, z), 0.12f, 0.45f, 0.18f, 12, stone, false, true);
            Shapes.Cylinder(a, ctx.pal, V(x, y + 2.98f, z), 0.45f, 0.1f, 0.22f, 12, dark);
        }

        static void Playground(Ctx ctx, float x, float y, float z, float rot)
        {
            var a = StaticAt(ctx, x, z);
            var M = Matrix4x4.TRS(V(x, y, z), Quaternion.Euler(0, rot * Mathf.Rad2Deg, 0), Vector3.one);
            var red = ctx.palette.UV("#e74c3c");
            var blue = ctx.palette.UV("#2f80ed");
            var yellow = ctx.palette.UV("#f6c90e");
            var green = ctx.palette.UV("#27ae60");
            var metal = ctx.palette.UV("#7f8c8d");
            var wood = ctx.palette.UV("#a0703c");
            var dark = ctx.palette.UV("#2c3e50");

            // Sand pit (axis-aligned; rot is 0 or PI).
            a.FloorRect(ctx.sand, x - 7.2f, z - 3.2f, x + 7.2f, z + 3.2f, y + 0.02f, 3f);
            foreach (var (sx0, sz0, sx1, sz1) in new[] { (-7.4f, -3.4f, 7.4f, -3.2f), (-7.4f, 3.2f, 7.4f, 3.4f), (-7.4f, -3.2f, -7.2f, 3.2f), (7.2f, -3.2f, 7.4f, 3.2f) })
                a.BoxFlat(ctx.pal, V(x + sx0, y, z + sz0), V(x + sx1, y + 0.18f, z + sz1), wood);

            // Swing set: A-frames at local x -5.2 and -0.8, bar between.
            foreach (float px in new[] { -5.2f, -0.8f })
            {
                foreach (float pz in new[] { -1.4f, 1.4f })
                {
                    var foot = new Vector3(px, 0, pz);
                    var topP = new Vector3(px, 2.5f, 0);
                    var mid = (foot + topP) * 0.5f;
                    float len = Vector3.Distance(foot, topP);
                    var rq = Quaternion.FromToRotation(Vector3.up, (topP - foot).normalized);
                    Shapes.Box(a, ctx.pal, Vector3.zero, new Vector3(0.12f, len, 0.12f), red, M * Matrix4x4.TRS(mid, rq, Vector3.one));
                }
            }
            Shapes.Box(a, ctx.pal, new Vector3(-3.0f, 2.5f, 0), new Vector3(4.7f, 0.12f, 0.12f), red, M);
            foreach (float sx in new[] { -4.0f, -2.0f })
            {
                Shapes.Box(a, ctx.pal, new Vector3(sx, 0.55f, 0), new Vector3(0.5f, 0.06f, 0.25f), sx < -3 ? blue : yellow, M);
                foreach (float cx in new[] { -0.22f, 0.22f })
                    Shapes.Box(a, ctx.pal, new Vector3(sx + cx, 1.53f, 0), new Vector3(0.025f, 1.94f, 0.025f), metal, M);
            }

            // Slide tower at local x 1.6..2.8 with a chute down to x ~6.
            foreach (float px in new[] { 1.7f, 2.7f })
            foreach (float pz in new[] { -0.6f, 0.6f })
                Shapes.Box(a, ctx.pal, new Vector3(px, 1.3f, pz), new Vector3(0.14f, 2.6f, 0.14f), wood, M);
            Shapes.Box(a, ctx.pal, new Vector3(2.2f, 1.5f, 0), new Vector3(1.3f, 0.12f, 1.4f), wood, M);
            Shapes.Box(a, ctx.pal, new Vector3(2.2f, 2.65f, 0), new Vector3(1.6f, 0.1f, 1.6f), green, M);
            Shapes.Box(a, ctx.pal, new Vector3(2.2f, 2.0f, 0.68f), new Vector3(1.2f, 0.06f, 0.05f), yellow, M);
            Shapes.Box(a, ctx.pal, new Vector3(2.2f, 2.0f, -0.68f), new Vector3(1.2f, 0.06f, 0.05f), yellow, M);
            for (int k = 0; k < 4; k++) Shapes.Box(a, ctx.pal, new Vector3(1.45f, 0.3f + k * 0.35f, 0), new Vector3(0.05f, 0.05f, 0.9f), metal, M);
            var chute = Matrix4x4.TRS(new Vector3(4.35f, 0.85f, 0), Quaternion.Euler(0, 0, -21f), Vector3.one);
            Shapes.Box(a, ctx.pal, Vector3.zero, new Vector3(3.6f, 0.06f, 0.75f), blue, M * chute);
            Shapes.Box(a, ctx.pal, new Vector3(0, 0.12f, 0.38f), new Vector3(3.6f, 0.22f, 0.05f), blue, M * chute);
            Shapes.Box(a, ctx.pal, new Vector3(0, 0.12f, -0.38f), new Vector3(3.6f, 0.22f, 0.05f), blue, M * chute);
            Shapes.Box(a, ctx.pal, new Vector3(5.9f, 0.1f, 0), new Vector3(0.4f, 0.2f, 0.3f), dark, M);
        }

        static void Crane(Ctx ctx, float x, float z)
        {
            var a = StaticAt(ctx, x, CityGen.CITY_MIN + 1f);
            var body = ctx.palette.UV("#e8a317");
            var dark = ctx.palette.UV("#3a3f44");
            var white = ctx.palette.UV("#eeeeee");
            var red = ctx.palette.UV("#c0392b");
            const float top = 30f;
            foreach (float lx in new[] { -7f, 7f })
            foreach (float lz in new[] { -9.5f, 9.5f })
            {
                Shapes.Box(a, ctx.pal, V(x + lx, top / 2f, z + lz), V(1.2f, top, 1.2f), body);
                Shapes.Box(a, ctx.pal, V(x + lx, 0.6f, z + lz), V(1.8f, 1.2f, 2.6f), dark);
            }
            foreach (float lz in new[] { -9.5f, 9.5f }) Shapes.Box(a, ctx.pal, V(x, top - 0.8f, z + lz), V(15.2f, 1.6f, 1.2f), body);
            foreach (float lx in new[] { -7f, 7f })
            {
                Shapes.Box(a, ctx.pal, V(x + lx, top - 0.8f, z), V(1.2f, 1.6f, 20.2f), body);
                Shapes.Box(a, ctx.pal, V(x + lx, 8f, z), V(0.8f, 0.8f, 19f), body);
            }
            Shapes.Box(a, ctx.pal, V(x, top + 2.5f, z + 2f), V(10f, 5f, 9f), white);
            Shapes.Box(a, ctx.pal, V(x, top + 5.2f, z + 2f), V(10.4f, 0.4f, 9.4f), red);
            // Boom over the water and the back boom with counterweight.
            Shapes.Box(a, ctx.pal, V(x, top + 1.2f, z - 22f), V(2.2f, 2.2f, 44f), body);
            Shapes.Box(a, ctx.pal, V(x, top + 1.2f, z + 14f), V(2.2f, 2.2f, 12f), body);
            Shapes.Box(a, ctx.pal, V(x, top - 0.6f, z + 18f), V(4f, 3.5f, 4f), dark);
            Shapes.Box(a, ctx.pal, V(x, top + 9f, z + 1f), V(1f, 14f, 1f), body);
            var stay = Matrix4x4.TRS(V(x, top + 9f, z - 10f), Quaternion.Euler(-47f, 0, 0), Vector3.one);
            Shapes.Box(a, ctx.pal, Vector3.zero, V(0.25f, 0.25f, 30f), dark, stay);
            Shapes.Box(a, ctx.pal, V(x, top - 1.8f, z - 4f), V(3f, 2.6f, 3f), white);
            Shapes.Box(a, ctx.pal, V(x, top - 1.6f, z - 4f - 1.52f), V(2.6f, 1.4f, 0.04f), ctx.palette.UV("#6f8fae"));
            Shapes.Box(a, ctx.pal, V(x, top - 2.5f, z - 30f), V(3f, 1.2f, 2f), dark);
            Shapes.Box(a, ctx.pal, V(x, top - 8f, z - 30f), V(0.08f, 11f, 0.08f), dark);
        }

        // ------------------------------------------------------------------ traffic signals

        static void BuildSignals(Ctx ctx)
        {
            const float c = CityGen.ROAD_W / 2f + 1.6f;
            var body = PropMeshes.SignalBody(ctx);
            var lamps = new[] { PropMeshes.SignalLamp(ctx, 0), PropMeshes.SignalLamp(ctx, 1), PropMeshes.SignalLamp(ctx, 2) };
            float ds = ctx.opt.propDistanceScale;
            foreach (var n in ctx.city.nodes)
            {
                if (n.neighbors.Count < 3) continue;
                foreach (var (fx, fz) in Arms(ctx.city, n))
                {
                    // Pole on the near-right corner of traffic approaching from this arm; heads face that traffic.
                    float px = n.x + fx * c - fz * c, pz = n.z + fz * c + fx * c;
                    float heading = Mathf.Atan2(fx, fz);
                    float y = ctx.Ground(px, pz);
                    var pos = V(px, y, pz);
                    int axis = CityLayout.IsNorthSouthApproach(fx, fz) ? 0 : 1;
                    // Always procedural: the lamps must be separate meshes that follow the signal cycle.
                    ctx.instances.Add(body, ctx.palInst, px, y, pz, heading, 1f, 450f * ds, true);
                    for (int k = 0; k < 3; k++) ctx.instances.Add(lamps[k], ctx.signalOff[k], px, y, pz, heading, 1f, 600f * ds, false, axis * 3 + k);
                }
            }
            PropMeshes.Release(ctx);
        }

        // ------------------------------------------------------------------ colliders

        static void BuildColliders(Ctx ctx)
        {
            var city = ctx.city;
            var root = new GameObject("Colliders").transform;
            root.SetParent(ctx.root, false);
            int count = 0;

            // Ground: one big slab under everything above the sea, plus raised blocks per chunk.
            var groundGo = new GameObject("GroundSlab") { layer = Layers.Ground, isStatic = true };
            groundGo.transform.SetParent(root, false);
            var slab = groundGo.AddComponent<BoxCollider>();
            float zMin = CityGen.WATER_Z, zMax = Far;
            slab.center = V(0, -1f, (zMin + zMax) / 2f);
            slab.size = V(Far * 2f, 2f, zMax - zMin);
            count++;
            for (int i = 0; i < ctx.chunks; i++)
            for (int j = 0; j < ctx.chunks; j++)
            {
                var acc = ctx.groundCol[i, j];
                if (acc.IsEmpty) continue;
                var mesh = acc.ToSingleMesh($"GroundCollision_{i}_{j}");
                ctx.result.meshes.Add(mesh);
                var go = new GameObject($"Blocks_{i}_{j}") { layer = Layers.Ground, isStatic = true };
                go.transform.SetParent(root, false);
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
                count++;
            }

            // Buildings: one GameObject per building (name "Building <id>") unless a catalog prefab brought its own.
            var bRoot = new GameObject("Buildings").transform;
            bRoot.SetParent(root, false);
            var footprints = new HashSet<(int, int, int, int)>();
            foreach (var b in city.buildings)
            {
                footprints.Add(Key(b.x - b.w / 2, b.z - b.d / 2, b.x + b.w / 2, b.z + b.d / 2));
                if (ctx.prefabBuildings.Contains(b.id)) continue;
                var go = new GameObject($"Building {b.id}") { layer = Layers.Building, isStatic = true };
                go.transform.SetParent(bRoot, false);
                var bc = go.AddComponent<BoxCollider>();
                float baseY = CityLayout.CurbHeight - 0.05f;
                bc.center = V(b.x, baseY + b.h / 2f, b.z);
                bc.size = V(b.w, b.h, b.d);
                count++;
            }

            // Data AABBs: world walls (Building layer), containers / playground / crane legs (Prop layer).
            var walls = new GameObject("WorldBounds") { layer = Layers.Building, isStatic = true };
            walls.transform.SetParent(root, false);
            var props = new GameObject("PropBoxes") { layer = Layers.Prop, isStatic = true };
            props.transform.SetParent(root, false);
            foreach (var a in city.colliders)
            {
                if (footprints.Contains(Key(a.minX, a.minZ, a.maxX, a.maxZ))) continue;
                bool wall = a.maxX - a.minX > 300f || a.maxZ - a.minZ > 300f;
                float baseY = wall ? -2f : ctx.Ground((a.minX + a.maxX) / 2f, (a.minZ + a.maxZ) / 2f);
                var bc = (wall ? walls : props).AddComponent<BoxCollider>();
                bc.center = V((a.minX + a.maxX) / 2f, baseY + (a.height + (wall ? 2f : 0f)) / 2f, (a.minZ + a.maxZ) / 2f);
                bc.size = V(a.maxX - a.minX, a.height + (wall ? 2f : 0f), a.maxZ - a.minZ);
                count++;
            }

            // Circles: trees, lamps, hydrants, bins, planters, fountain, playground posts -> capsules (Prop layer).
            var heights = new Dictionary<(int, int), float>();
            void H(float x, float z, float h) => heights[((int)Mathf.Round(x * 10), (int)Mathf.Round(z * 10))] = h;
            foreach (var t in city.trees) H(t.x, t.z, 4f * t.s);
            foreach (var p in city.props)
                if (p.kind == PropKind.Lamp) H(p.x, p.z, 7f);
                else if (p.kind == PropKind.Hydrant) H(p.x, p.z, 0.9f);
            foreach (var d in city.decor)
                if (d.kind == DecorKind.Bin) H(d.x, d.z, 1f);
                else if (d.kind == DecorKind.Planter) H(d.x, d.z, 0.9f);
                else if (d.kind == DecorKind.Fountain) H(d.x, d.z, 1.2f);
            var circleRoots = new Dictionary<(int, int), GameObject>();
            foreach (var c in city.circles)
            {
                var ch = ctx.ChunkAt(c.x, c.z);
                if (!circleRoots.TryGetValue(ch, out var go))
                {
                    go = new GameObject($"PropCapsules_{ch.Item1}_{ch.Item2}") { layer = Layers.Prop, isStatic = true };
                    go.transform.SetParent(root, false);
                    circleRoots[ch] = go;
                }
                float h = heights.TryGetValue(((int)Mathf.Round(c.x * 10), (int)Mathf.Round(c.z * 10)), out var hh) ? hh : 2.6f;
                var cap = go.AddComponent<CapsuleCollider>();
                float r = Mathf.Max(0.08f, c.r);
                float y = ctx.Ground(c.x, c.z);
                cap.radius = r;
                cap.height = Mathf.Max(h, r * 2f);
                cap.center = V(c.x, y + cap.height / 2f, c.z);
                count++;
            }

            // Benches have no data colliders; add small boxes so you can't drive through them.
            var benchRoot = new GameObject("BenchBoxes") { layer = Layers.Prop, isStatic = true };
            benchRoot.transform.SetParent(root, false);
            foreach (var p in city.props)
            {
                if (p.kind != PropKind.Bench || InPond(city, p.x, p.z, 1.5f)) continue;
                var child = new GameObject("Bench") { layer = Layers.Prop, isStatic = true };
                child.transform.SetParent(benchRoot.transform, false);
                child.transform.SetPositionAndRotation(V(p.x, ctx.Ground(p.x, p.z), p.z), WorldMath.HeadingToRotation(p.rot));
                var bc = child.AddComponent<BoxCollider>();
                bc.center = V(0, 0.45f, -0.05f);
                bc.size = V(1.8f, 0.9f, 0.55f);
                count++;
            }
            ctx.result.colliders = count;
        }

        static (int, int, int, int) Key(float a, float b, float c, float d) =>
            ((int)Mathf.Round(a * 10), (int)Mathf.Round(b * 10), (int)Mathf.Round(c * 10), (int)Mathf.Round(d * 10));
    }
}
