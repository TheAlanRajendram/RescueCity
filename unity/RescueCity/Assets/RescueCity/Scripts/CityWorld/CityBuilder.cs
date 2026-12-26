using System;
using System.Collections.Generic;
using System.Diagnostics;
using RescueCity.Contracts;
using RescueCity.Core;
using RescueCity.World;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace RescueCity.CityWorld
{
    /// <summary>Settings for <see cref="CityBuilder.Build"/>.</summary>
    [Serializable]
    public sealed class CityBuildOptions
    {
        [Tooltip("Blocks per chunk side; static meshes are merged per chunk.")]
        public int chunkBlocks = 4;
        public bool colliders = true;
        public bool props = true;
        [Tooltip("Ask the PrefabCatalog for buildings/props first; empty slots fall back to procedural placeholders.")]
        public bool useCatalog = true;
        public PrefabCatalog catalog;
        [Tooltip("Catalog slots that are ignored in favour of the procedural version (visual review: these looked worse, " +
                 "did not match the data, e.g. single-colour containers, a construction crane in the harbour, or lose features " +
                 "such as night glow on lamps).")]
        public string[] proceduralKeys = DefaultProceduralKeys;

        public static readonly string[] DefaultProceduralKeys =
        {
            CatalogKeys.BuildingTower, CatalogKeys.BuildingOffice, CatalogKeys.PropContainer, CatalogKeys.PropCrane,
            CatalogKeys.PropPlayground, CatalogKeys.PropFountain, CatalogKeys.PropLamp, CatalogKeys.PropTrafficLight,
        };
        [Tooltip("Compress generated textures (DXT). Slower build, much less memory.")]
        public bool compressTextures = true;
        [Tooltip("Keep CPU copies of textures (editor baking saves them as assets).")]
        public bool readableTextures;
        [Tooltip("Scale for instanced prop draw distances.")]
        public float propDistanceScale = 1f;
    }

    /// <summary>What the builder produced (plus timing / statistics).</summary>
    public sealed class CityBuildResult
    {
        public GameObject root;
        public CityVisuals visuals;
        public double seconds;
        public int staticRenderers, triangles, instanceBatches, instances, colliders;
        public readonly List<Mesh> meshes = new List<Mesh>();
        public readonly List<Material> materials = new List<Material>();
        public readonly List<Texture2D> textures = new List<Texture2D>();
        public readonly Dictionary<string, double> timings = new Dictionary<string, double>();

        public override string ToString() =>
            $"city built in {seconds:0.00}s: {staticRenderers} static renderers, {triangles:N0} static tris, {instanceBatches} instance batches ({instances:N0} instances), {colliders} colliders";
    }

    /// <summary>
    /// Turns <see cref="City"/> data into a 3D city: roads with markings, raised sidewalks, block interiors, buildings,
    /// props, signals, water and colliders. Deterministic for a given city; usable at runtime and from editor scripts.
    /// </summary>
    public static partial class CityBuilder
    {
        public static CityBuildResult Build(City city, Transform parent, CityBuildOptions options = null)
        {
            options ??= new CityBuildOptions();
            var sw = Stopwatch.StartNew();
            var ctx = new Ctx(city, options);
            var root = new GameObject("City");
            if (parent) root.transform.SetParent(parent, false);
            ctx.root = root.transform;
            ctx.result.root = root;

            ctx.Time("materials", () => ctx.CreateMaterials());
            ctx.Time("ground", () => BuildGround(ctx));
            ctx.Time("buildings", () => BuildBuildings(ctx));
            if (options.props) ctx.Time("props", () => BuildProps(ctx));
            ctx.Time("signals", () => BuildSignals(ctx));
            if (options.colliders) ctx.Time("colliders", () => BuildColliders(ctx));
            ctx.Time("finish", () => Finish(ctx));

            ctx.result.seconds = sw.Elapsed.TotalSeconds;
            return ctx.result;
        }

        /// <summary>Shared state for one build.</summary>
        sealed class Ctx
        {
            public readonly City city;
            public readonly CityBuildOptions opt;
            public readonly CityBuildResult result = new CityBuildResult();
            public readonly Rng rng;
            public Transform root;
            public readonly int chunks;
            public readonly Palette palette = new Palette();
            public readonly MaterialFactory mf = new MaterialFactory();
            public PrefabCatalog catalog;
        [Tooltip("Catalog slots that are ignored in favour of the procedural version (visual review: these looked worse, " +
                 "did not match the data, e.g. single-colour containers, a construction crane in the harbour, or lose features " +
                 "such as night glow on lamps).")]
        public string[] proceduralKeys = DefaultProceduralKeys;

        public static readonly string[] DefaultProceduralKeys =
        {
            CatalogKeys.BuildingTower, CatalogKeys.BuildingOffice, CatalogKeys.PropContainer, CatalogKeys.PropCrane,
            CatalogKeys.PropPlayground, CatalogKeys.PropFountain, CatalogKeys.PropLamp, CatalogKeys.PropTrafficLight,
        };

            // Per-chunk accumulators.
            public readonly MeshAccumulator[,] ground, buildings, groundCol;
            public readonly MeshAccumulator surroundings = new MeshAccumulator();
            public readonly InstanceCollector instances = new InstanceCollector();
            public readonly List<CityVisuals.NightMaterial> night = new List<CityVisuals.NightMaterial>();
            public readonly List<Vector3> lampLights = new List<Vector3>();
            public readonly HashSet<int> prefabBuildings = new HashSet<int>();

            // Materials.
            public Material pal, palInst, asphalt, pavers, curb, plaza, lawn, lot, path, sand, quay, grassOuter, roofFlat, storefront,
                shopSigns, awning, helipad, sea, pond, lampGlow, signGlow, foliage;
            public readonly Dictionary<Role, Material> stationSign = new Dictionary<Role, Material>();
            public readonly Dictionary<(FacadeKind, string), Material> facade = new Dictionary<(FacadeKind, string), Material>();
            public readonly Dictionary<string, Material> roofTiles = new Dictionary<string, Material>();
            public readonly Dictionary<FacadeKind, FacadeSet> facadeSets = new Dictionary<FacadeKind, FacadeSet>();
            public Texture2D roofTileTex, roofTileNormal;
            public readonly Material[] signalOn = new Material[3], signalOff = new Material[3];
            public readonly List<Material> containers = new List<Material>();

            public Ctx(City city, CityBuildOptions opt)
            {
                this.city = city;
                this.opt = opt;
                rng = new Rng(city.seed + 99);
                chunks = CityLayout.ChunkCount(Mathf.Max(1, opt.chunkBlocks));
                ground = new MeshAccumulator[chunks, chunks];
                buildings = new MeshAccumulator[chunks, chunks];
                groundCol = new MeshAccumulator[chunks, chunks];
                for (int i = 0; i < chunks; i++)
                for (int j = 0; j < chunks; j++)
                {
                    ground[i, j] = new MeshAccumulator();
                    buildings[i, j] = new MeshAccumulator();
                    groundCol[i, j] = new MeshAccumulator();
                }
                catalog = opt.useCatalog ? (opt.catalog ? opt.catalog : PrefabCatalog.Instance) : null;
            }

            public int ChunkBlocks => Mathf.Max(1, opt.chunkBlocks);
            public (int, int) Chunk(Block b) => CityLayout.ChunkOf(b, ChunkBlocks);
            public (int, int) ChunkAt(float x, float z) => CityLayout.ChunkAt(x, z, ChunkBlocks);
            public float Ground(float x, float z) => CityLayout.GroundHeight(city, x, z);

            public void Time(string label, Action a)
            {
                var sw = Stopwatch.StartNew();
                a();
                result.timings[label] = sw.Elapsed.TotalMilliseconds;
            }

            public Texture2D Track(Texture2D t)
            {
                if (t && !result.textures.Contains(t)) result.textures.Add(t);
                return t;
            }

            public bool HasCatalog(string key) => catalog && catalog.Has(key) && System.Array.IndexOf(opt.proceduralKeys ?? System.Array.Empty<string>(), key) < 0;

            public CityTextureLibrary tex;

            public void CreateMaterials()
            {
                TexPainter.CompressEnabled = opt.compressTextures;
                TexPainter.KeepReadable = opt.readableTextures;
                tex = CityTextureLibrary.Generate();
                result.timings["textures.paint"] = tex.paintMs;
                result.timings["textures.upload"] = tex.uploadMs;
                foreach (var t in tex.all) Track(t);
                Track(palette.Texture);
                var hex = (Func<string, Color>)CityTextures.Hex;
                pal = mf.Make("city-palette", palette.Texture, Color.white, 0.25f);
                palInst = mf.Make("city-palette-instanced", palette.Texture, Color.white, 0.3f, instancing: true);

                asphalt = mf.Make("asphalt", tex.asphalt, Color.white, 1f, tex.asphaltN, 0.6f);
                pavers = mf.Make("sidewalk", tex.pavers, Color.white, 1f, tex.paversN, 0.8f);
                curb = mf.Make("curb", tex.concrete, hex("#e4e2dc"), 1f, tex.concreteN, 0.5f);
                lot = mf.Make("lot", tex.concrete, hex("#c4c2bc"), 1f, tex.concreteN, 0.7f);
                quay = mf.Make("quay", tex.concrete, hex("#b9b6ae"), 1f, tex.concreteN, 0.7f);
                plaza = mf.Make("plaza", tex.plaza, Color.white, 1f, tex.plazaN, 0.8f);
                lawn = mf.Make("lawn", tex.grass, Color.white, 1f);
                grassOuter = mf.Make("grass-outer", tex.grassMacro, Color.white, 1f);
                path = mf.Make("park-path", tex.gravel, Color.white, 1f);
                sand = mf.Make("sand", tex.sand, Color.white, 1f);
                roofFlat = mf.Make("roof-flat", tex.flatRoof, Color.white, 1f);
                roofTileTex = tex.roofTiles;
                roofTileNormal = tex.roofTilesN;
                storefront = mf.Make("storefronts", tex.storefront, Color.white, 1f, null, 1f, tex.storefrontNight, Color.black);
                night.Add(new CityVisuals.NightMaterial(storefront, Color.black, Color.white * 1.3f));
                shopSigns = mf.Make("shop-signs", tex.shopSigns, Color.white, 1f, null, 1f, tex.shopSigns, Color.white * 0.12f);
                night.Add(new CityVisuals.NightMaterial(shopSigns, Color.white * 0.12f, Color.white * 1.4f));
                foreach (var kv in tex.stationSigns)
                {
                    var m = mf.Make($"sign-{kv.Key}", kv.Value, Color.white, 1f, null, 1f, kv.Value, Color.white * 0.15f);
                    stationSign[kv.Key] = m;
                    night.Add(new CityVisuals.NightMaterial(m, Color.white * 0.15f, Color.white * 1.6f));
                }
                awning = mf.Make("awnings", tex.awnings, Color.white, 1f);
                helipad = mf.Make("helipad", tex.helipad, Color.white, 0.3f);

                sea = mf.Make("sea", null, hex("#2a6a8c"), 0.93f, tex.water, 0.35f);
                sea.SetTextureScale("_BaseMap", new Vector2(1f / 9f, 1f / 9f));
                pond = mf.Make("pond", null, hex("#3b7d8f"), 0.95f, tex.water, 0.25f);
                pond.SetTextureScale("_BaseMap", new Vector2(1f / 4f, 1f / 4f));

                lampGlow = mf.Make("lamp-glow", null, hex("#fff3d6"), 0.5f, null, 1f, null, hex("#ffe2a8") * 0.1f, instancing: true);
                night.Add(new CityVisuals.NightMaterial(lampGlow, hex("#ffe2a8") * 0.1f, hex("#ffd590") * 6f));
                signGlow = mf.Make("sign-glow", palette.Texture, Color.white, 0.4f, null, 1f, palette.Texture, Color.white * 0.25f);
                night.Add(new CityVisuals.NightMaterial(signGlow, Color.white * 0.25f, Color.white * 1.5f));

                string[] sig = { "#ff2a1a", "#ffb300", "#25e05a" };
                for (int k = 0; k < 3; k++)
                {
                    var col = hex(sig[k]);
                    signalOn[k] = mf.Make($"signal-on-{k}", null, col, 0.8f, null, 1f, null, col * 5f, instancing: true);
                    signalOff[k] = mf.Make($"signal-off-{k}", null, Color.Lerp(col, Color.black, 0.82f), 0.8f, instancing: true);
                }

                foliage = mf.Make("foliage", palette.Texture, Color.white, 0.1f, instancing: true);

                foreach (var h in ContainerColors)
                    containers.Add(mf.Make($"container-{h}", tex.container, hex(h), 0.6f, tex.containerN, 0.8f, instancing: true));
            }

            public FacadeSet FacadeSetFor(FacadeKind k) => tex.facades[k];
            public Material Facade(FacadeKind k, string tint)
            {
                if (!facade.TryGetValue((k, tint), out var m))
                {
                    var s = FacadeSetFor(k);
                    m = mf.Make($"facade-{k}-{tint}", s.albedo, CityTextures.Hex(tint), k == FacadeKind.Tower ? 0.9f : 0.75f, s.normal, 0.7f, s.night, Color.black);
                    facade[(k, tint)] = m;
                    night.Add(new CityVisuals.NightMaterial(m, Color.black, Color.white * 1.15f));
                }
                return m;
            }

            public Material RoofTiles(string tint)
            {
                if (!roofTiles.TryGetValue(tint, out var m))
                {
                    m = mf.Make($"roof-{tint}", roofTileTex, CityTextures.Hex(tint), 0.5f, roofTileNormal, 0.8f);
                    roofTiles[tint] = m;
                }
                return m;
            }
        }

        static readonly string[] ContainerColors = { "#c0392b", "#2471a3", "#239b56", "#d68910", "#7d3c98", "#17a589" };

        static void Finish(Ctx ctx)
        {
            ctx.palette.Apply();
            var res = ctx.result;
            var staticRoot = new GameObject("Static").transform;
            staticRoot.SetParent(ctx.root, false);
            for (int i = 0; i < ctx.chunks; i++)
            for (int j = 0; j < ctx.chunks; j++)
            {
                AddStatic(ctx, staticRoot, $"Ground_{i}_{j}", ctx.ground[i, j], ShadowCastingMode.Off, Layers.Ground);
                AddStatic(ctx, staticRoot, $"Buildings_{i}_{j}", ctx.buildings[i, j], ShadowCastingMode.On, Layers.Building);
            }
            AddStatic(ctx, staticRoot, "Surroundings", ctx.surroundings, ShadowCastingMode.Off, Layers.Ground);

            var vis = ctx.root.gameObject.AddComponent<CityVisuals>();
            vis.batches = ctx.instances.Build(out int count);
            vis.signalOn = ctx.signalOn;
            vis.signalOff = ctx.signalOff;
            vis.nightMaterials = ctx.night;
            vis.sea = ctx.sea;
            vis.pond = ctx.pond;
            vis.lampPositions = ctx.lampLights.ToArray();
            // Only objects this build created; catalog prefab meshes/materials are shared assets and must never be destroyed.
            vis.ownedMeshes = new List<Mesh>(res.meshes);
            vis.ownedMaterials = new List<Material>(ctx.mf.Created);
            vis.ownedTextures = new List<Texture2D>(res.textures);
            vis.propDistanceScale = ctx.opt.propDistanceScale;
            vis.citySeed = ctx.city.seed;

            vis.SetNight(0f);
            vis.SetSignals(SignalColor.Green, SignalColor.Red);
            res.visuals = vis;
            res.instanceBatches = vis.batches.Count;
            res.instances = count;
            res.materials.AddRange(ctx.mf.Created);
        }

        static void AddStatic(Ctx ctx, Transform parent, string name, MeshAccumulator acc, ShadowCastingMode shadows, int layer)
        {
            if (acc.IsEmpty) return;
            var mesh = acc.ToMesh(name, out var mats);
            var go = new GameObject(name) { layer = layer, isStatic = true };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = shadows;
            mr.receiveShadows = true;
            mr.lightProbeUsage = LightProbeUsage.BlendProbes;
            ctx.result.meshes.Add(mesh);
            ctx.result.staticRenderers++;
            ctx.result.triangles += (int)(mesh.GetIndexCount(0) / 3);
            for (int s = 1; s < mesh.subMeshCount; s++) ctx.result.triangles += (int)(mesh.GetIndexCount(s) / 3);
        }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
    }
}
