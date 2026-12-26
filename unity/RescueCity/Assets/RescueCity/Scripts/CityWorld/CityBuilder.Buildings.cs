using System.Collections.Generic;
using RescueCity.Contracts;
using RescueCity.Core;
using RescueCity.World;
using UnityEngine;

namespace RescueCity.CityWorld
{
    public static partial class CityBuilder
    {
        static readonly string[] TowerTints = { "#d4e6f7", "#d9ebe2", "#efe5d6", "#cdd5ee" };
        static readonly string[] OfficeTints = { "#ece5d8", "#d7dce2", "#e9d9c4", "#d2dcd3" };
        static readonly string[] ShopTints = { "#c96f55", "#b85c48", "#dba57d", "#e3cba4", "#a3bacc", "#d6bcdc" };
        static readonly string[] HouseTints = { "#f6d9a6", "#a9d9f2", "#f2b9b9", "#c9e8b1", "#fff3c4", "#d8caf2", "#f9c9a2", "#ececec" };
        static readonly string[] WarehouseTints = { "#a7b8c8", "#c8b8a0", "#b0c8b0", "#d0d0d0" };
        static readonly string[] RoofTints = { "#9c4434", "#4d5866", "#6e523c", "#34557a" };
        static readonly string[] DoorColors = { "#7a4a2a", "#2f5f8a", "#a33a3a", "#3d6b3d", "#f2f2f2" };

        public static string CatalogKeyFor(BuildingKind k)
        {
            switch (k)
            {
                case BuildingKind.Tower: return CatalogKeys.BuildingTower;
                case BuildingKind.Office: return CatalogKeys.BuildingOffice;
                case BuildingKind.Shop: return CatalogKeys.BuildingShop;
                case BuildingKind.House: return CatalogKeys.BuildingHouse;
                case BuildingKind.Warehouse: return CatalogKeys.BuildingWarehouse;
                case BuildingKind.Police: return CatalogKeys.BuildingPolice;
                case BuildingKind.Fire: return CatalogKeys.BuildingFire;
                default: return CatalogKeys.BuildingHospital;
            }
        }

        static void BuildBuildings(Ctx ctx)
        {
            Transform prefabParent = null;
            foreach (var b in ctx.city.buildings)
            {
                var blk = ctx.city.blocks[b.block];
                string key = CatalogKeyFor(b.kind);
                if (ctx.HasCatalog(key))
                {
                    if (!prefabParent)
                    {
                        prefabParent = new GameObject("CatalogBuildings").transform;
                        prefabParent.SetParent(ctx.root, false);
                    }
                    if (SpawnBuildingPrefab(ctx, b, blk, key, prefabParent)) continue;
                }
                var (ci, cj) = ctx.Chunk(blk);
                var acc = ctx.buildings[ci, cj];
                var rng = new Rng(ctx.city.seed * 7919 + b.id * 31 + 5);
                switch (b.kind)
                {
                    case BuildingKind.House: House(ctx, acc, b, blk, rng); break;
                    case BuildingKind.Shop: Shop(ctx, acc, b, blk, rng); break;
                    case BuildingKind.Tower:
                    case BuildingKind.Office: Tower(ctx, acc, b, rng); break;
                    case BuildingKind.Warehouse: Warehouse(ctx, acc, b, rng); break;
                    default: Station(ctx, acc, b, rng); break;
                }
            }
            foreach (var blk in ctx.city.blocks)
                if (!blk.hasSpecial && blk.district == District.Suburbs) SuburbHedges(ctx, blk);
        }

        /// <summary>Direction (unit x or z) from the block centre to the nearest road for a building.</summary>
        static Vector3 RoadSide(Building b, Block blk)
        {
            float dx = b.x - blk.cx, dz = b.z - blk.cz;
            if (Mathf.Abs(dx) > Mathf.Abs(dz)) return new Vector3(Mathf.Sign(dx), 0, 0);
            return new Vector3(0, 0, dz < 0 ? -1 : 1);
        }

        // ------------------------------------------------------------------ catalog buildings

        static bool SpawnBuildingPrefab(Ctx ctx, Building b, Block blk, string key, Transform parent)
        {
            var entry = ctx.catalog.Find(key);
            if (entry == null) return false;
            var side = b.kind == BuildingKind.Police || b.kind == BuildingKind.Fire || b.kind == BuildingKind.Hospital ? Vector3.back : RoadSide(b, blk);
            bool swap = Mathf.Abs(side.x) > 0.5f;
            float w = swap ? b.d : b.w, d = swap ? b.w : b.d;

            // Pick the variant that fits the lot best (preferring the data's variant); reject anything that would need
            // a strong or non-uniform stretch so the art keeps its proportions.
            int best = -1;
            Vector3 bestScale = Vector3.one;
            float bestErr = float.MaxValue;
            int count = entry.prefabs.Count;
            for (int k = 0; k < count; k++)
            {
                int idx = (Mathf.Abs(b.variant) + k) % count;
                var prefab = entry.prefabs[idx];
                if (!prefab || !TryPrefabBounds(prefab, out var pb)) continue;
                var size = pb.size * entry.scale;
                if (!CatalogFit.TryFit(size.x, size.z, w, d, out var scale, out float err)) continue;
                if (k == 0) err *= 0.8f;
                if (err < bestErr)
                {
                    bestErr = err;
                    best = idx;
                    bestScale = scale;
                }
            }
            if (best < 0) return false;

            var go = Object.Instantiate(entry.prefabs[best], Vector3.zero, Quaternion.identity, parent);
            go.name = $"Building {b.id} ({key})";
            go.transform.localScale = Vector3.Scale(go.transform.localScale * entry.scale, bestScale);
            go.transform.rotation = Quaternion.LookRotation(side, Vector3.up);
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                var bb = renderers[0].bounds;
                foreach (var r in renderers) bb.Encapsulate(r.bounds);
                go.transform.position += new Vector3(b.x - bb.center.x, CityLayout.CurbHeight - 0.05f - bb.min.y, b.z - bb.center.z);
            }
            SetLayerRecursive(go, Layers.Building);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            if (go.GetComponentInChildren<Collider>()) ctx.prefabBuildings.Add(b.id);
            return true;
        }

        static bool TryPrefabBounds(GameObject prefab, out Bounds b)
        {
            b = default;
            var rs = prefab.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return false;
            var inv = prefab.transform.worldToLocalMatrix;
            bool first = true;
            foreach (var r in rs)
            {
                var rb = r.bounds;
                var c = inv.MultiplyPoint3x4(rb.center);
                var e = inv.MultiplyVector(rb.extents);
                var lb = new Bounds(c, new Vector3(Mathf.Abs(e.x), Mathf.Abs(e.y), Mathf.Abs(e.z)) * 2f);
                if (first) b = lb;
                else b.Encapsulate(lb);
                first = false;
            }
            return true;
        }
        // ------------------------------------------------------------------ shared pieces

        const float StoreEps = 1.5f / 1280f;

        /// <summary>Four facade walls of an axis-aligned mass with an optional storefront band at the bottom.</summary>
        static void Mass(Ctx ctx, MeshAccumulator acc, float x0, float z0, float x1, float z1, float yb, float yt, FacadeKind kind, string tint,
            int baseRow, Rng rng, float baseH = CityTextures.StorefrontH)
        {
            var mat = ctx.Facade(kind, tint);
            var set = ctx.FacadeSetFor(kind);
            var c0 = V(x0, 0, z0);
            var c1 = V(x0, 0, z1);
            var c2 = V(x1, 0, z1);
            var c3 = V(x1, 0, z0);
            var sides = new[] { (c0, c3, Vector3.back), (c3, c2, Vector3.right), (c2, c1, Vector3.forward), (c1, c0, Vector3.left) };
            float ft = CityTextures.FacadeTiles;
            foreach (var (a, b, n) in sides)
            {
                float len = Vector3.Distance(a, b);
                float yUp = yb;
                if (baseRow >= 0 && yt - yb > baseH + 2f)
                {
                    yUp = yb + baseH;
                    int modules = Mathf.Max(1, Mathf.RoundToInt(len / CityTextures.StorefrontModule));
                    float vt = 1f - baseRow / (float)CityTextures.StorefrontRows - StoreEps;
                    float vb = 1f - (baseRow + 1) / (float)CityTextures.StorefrontRows + StoreEps;
                    acc.QuadN(ctx.storefront, V(a.x, yb, a.z), V(a.x, yUp, a.z), V(b.x, yUp, b.z), V(b.x, yb, b.z),
                        new Vector2(0, vb), new Vector2(0, vt), new Vector2(modules, vt), new Vector2(modules, vb), n);
                }
                int tiles = Mathf.Max(1, Mathf.RoundToInt(len / set.tileW));
                int rows = Mathf.Max(1, Mathf.RoundToInt((yt - yUp) / set.tileH));
                float u0 = rng.Int(0, 1) / ft, v0 = rng.Int(0, 1) / ft;
                float u1 = u0 + tiles / ft, v1 = v0 + rows / ft;
                acc.QuadN(mat, V(a.x, yUp, a.z), V(a.x, yt, a.z), V(b.x, yt, b.z), V(b.x, yUp, b.z),
                    new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0), n);
            }
        }

        static Color Darker(string hex, float k)
        {
            var c = CityTextures.Hex(hex);
            return new Color(c.r * k, c.g * k, c.b * k);
        }

        /// <summary>Flat roof with membrane, parapet (cornice) and optional rooftop units.</summary>
        static void FlatRoof(Ctx ctx, MeshAccumulator acc, float x0, float z0, float x1, float z1, float y, float parapetH, Vector2 parapetUv, Material roof = null)
        {
            acc.FloorRect(roof ? roof : ctx.roofFlat, x0, z0, x1, z1, y, 8f);
            const float t = 0.35f, o = 0.12f;
            acc.BoxFlat(ctx.pal, V(x0 - o, y - 0.25f, z0 - o), V(x1 + o, y + parapetH, z0 + t), parapetUv);
            acc.BoxFlat(ctx.pal, V(x0 - o, y - 0.25f, z1 - t), V(x1 + o, y + parapetH, z1 + o), parapetUv);
            acc.BoxFlat(ctx.pal, V(x0 - o, y - 0.25f, z0 + t), V(x0 + t, y + parapetH, z1 - t), parapetUv, 16 | 32);
            acc.BoxFlat(ctx.pal, V(x1 - t, y - 0.25f, z0 + t), V(x1 + o, y + parapetH, z1 - t), parapetUv, 16 | 32);
        }

        static void RoofUnits(Ctx ctx, MeshAccumulator acc, float cx, float cz, float w, float d, float y, int count, Rng rng)
        {
            var grey = ctx.palette.UV("#a9adb2");
            var dark = ctx.palette.UV("#7d8288");
            for (int u = 0; u < count; u++)
            {
                float sx = rng.Range(2f, 4.5f), sy = rng.Range(1.2f, 2.4f), sz = rng.Range(2f, 3.5f);
                float px = cx + rng.Range(-w / 4f, w / 4f), pz = cz + rng.Range(-d / 4f, d / 4f);
                acc.BoxFlat(ctx.pal, V(px - sx / 2, y, pz - sz / 2), V(px + sx / 2, y + sy, pz + sz / 2), u % 2 == 0 ? grey : dark, 8);
                if (rng.Chance(0.5))
                    Shapes.Cylinder(acc, ctx.pal, V(px, y + sy, pz), 0.5f, 0.5f, 0.35f, 10, dark);
            }
        }

        // ------------------------------------------------------------------ building kinds

        static void Tower(Ctx ctx, MeshAccumulator acc, Building b, Rng rng)
        {
            var kind = b.kind == BuildingKind.Tower ? FacadeKind.Tower : FacadeKind.Office;
            string tint = (kind == FacadeKind.Tower ? TowerTints : OfficeTints)[b.color % 4];
            float y0 = CityLayout.CurbHeight - 0.05f, top = y0 + b.h;
            float x0 = b.x - b.w / 2, x1 = b.x + b.w / 2, z0 = b.z - b.d / 2, z1 = b.z + b.d / 2;
            var trim = ctx.palette.UV(Darker(tint, kind == FacadeKind.Tower ? 0.78f : 0.85f));
            bool tiered = kind == FacadeKind.Tower && b.h > 55f && b.variant != 2;
            if (tiered)
            {
                float split = y0 + Mathf.Round(b.h * 0.62f / 3.5f) * 3.5f;
                float ins = Mathf.Min(b.w, b.d) * 0.16f;
                Mass(ctx, acc, x0, z0, x1, z1, y0, split, kind, tint, 3, rng);
                FlatRoof(ctx, acc, x0, z0, x1, z1, split, 0.9f, trim);
                Mass(ctx, acc, x0 + ins, z0 + ins, x1 - ins, z1 - ins, split, top, kind, tint, -1, rng);
                FlatRoof(ctx, acc, x0 + ins, z0 + ins, x1 - ins, z1 - ins, top, 1.0f, trim);
                RoofUnits(ctx, acc, b.x, b.z, b.w - 2 * ins, b.d - 2 * ins, top, rng.Int(1, 2), rng);
            }
            else
            {
                Mass(ctx, acc, x0, z0, x1, z1, y0, top, kind, tint, 3, rng);
                FlatRoof(ctx, acc, x0, z0, x1, z1, top, kind == FacadeKind.Tower ? 1.1f : 0.9f, trim);
                RoofUnits(ctx, acc, b.x, b.z, b.w, b.d, top, rng.Int(1, 3), rng);
            }
            // Lobby canopy on every side over the entrance module.
            var canopy = ctx.palette.UV("#5d656d");
            acc.BoxFlat(ctx.pal, V(b.x - 3, y0 + 3.6f, z0 - 1.6f), V(b.x + 3, y0 + 3.85f, z0), canopy);
            acc.BoxFlat(ctx.pal, V(b.x - 3, y0 + 3.6f, z1), V(b.x + 3, y0 + 3.85f, z1 + 1.6f), canopy);
            if (kind == FacadeKind.Tower && b.h > 70f)
            {
                // Mechanical penthouse and antenna on the tallest towers.
                float ins = tiered ? Mathf.Min(b.w, b.d) * 0.16f : 0f;
                float pw = (b.w - 2 * ins) * 0.4f, pd = (b.d - 2 * ins) * 0.4f;
                acc.BoxFlat(ctx.pal, V(b.x - pw / 2, top, b.z - pd / 2), V(b.x + pw / 2, top + 3.5f, b.z + pd / 2), trim, 8);
                Shapes.Cylinder(acc, ctx.pal, V(b.x, top + 3.5f, b.z), 0.25f, 0.08f, 9f, 6, ctx.palette.UV("#c8ccd0"));
                acc.BoxFlat(ctx.signGlow, V(b.x - 0.15f, top + 12.4f, b.z - 0.15f), V(b.x + 0.15f, top + 12.7f, b.z + 0.15f), ctx.palette.UV("#ff3b30"));
            }
        }

        static void Shop(Ctx ctx, MeshAccumulator acc, Building b, Block blk, Rng rng)
        {
            string tint = ShopTints[b.color % ShopTints.Length];
            float y0 = CityLayout.CurbHeight - 0.05f, top = y0 + b.h;
            float x0 = b.x - b.w / 2, x1 = b.x + b.w / 2, z0 = b.z - b.d / 2, z1 = b.z + b.d / 2;
            int row = b.variant % 3;
            Mass(ctx, acc, x0, z0, x1, z1, y0, top, FacadeKind.Shop, tint, row, rng);
            FlatRoof(ctx, acc, x0, z0, x1, z1, top, 0.8f, ctx.palette.UV("#e9e1d3"));
            RoofUnits(ctx, acc, b.x, b.z, b.w, b.d, top, rng.Int(0, 2), rng);

            // Awning and sign on the side facing the nearest road.
            var n = RoadSide(b, blk);
            var t = new Vector3(n.z, 0, -n.x);
            float faceLen = Mathf.Abs(n.x) > 0.5f ? b.d : b.w;
            var faceC = V(b.x, 0, b.z) + n * ((Mathf.Abs(n.x) > 0.5f ? b.w : b.d) / 2f);
            float aw = Mathf.Min(faceLen - 2f, 12f) / 2f;
            int awRow = rng.Int(0, CityTextures.AwningRows - 1);
            float vb = 1f - (awRow + 1f) / CityTextures.AwningRows + 0.02f, vt = 1f - awRow / (float)CityTextures.AwningRows - 0.08f;
            float yHi = y0 + 3.35f, yLo = y0 + 2.75f, depth = 1.7f;
            var pA = faceC - t * aw + Vector3.up * yHi + n * 0.02f;
            var pB = faceC + t * aw + Vector3.up * yHi + n * 0.02f;
            var pC = faceC + t * aw + Vector3.up * yLo + n * depth;
            var pD = faceC - t * aw + Vector3.up * yLo + n * depth;
            float u1 = aw * 2f / 1.5f;
            acc.QuadFacing(ctx.awning, pA, pB, pC, pD, n + Vector3.up, new Vector2(0, vt), new Vector2(u1, vt), new Vector2(u1, vb), new Vector2(0, vb));
            acc.QuadFacing(ctx.awning, pA, pB, pC, pD, -n - Vector3.up, new Vector2(0, vt), new Vector2(u1, vt), new Vector2(u1, vb), new Vector2(0, vb));
            var vA = pD + Vector3.down * 0.3f;
            var vB = pC + Vector3.down * 0.3f;
            acc.QuadFacing(ctx.awning, pD, pC, vB, vA, n, new Vector2(0, vb + 0.05f), new Vector2(u1, vb + 0.05f), new Vector2(u1, vb), new Vector2(0, vb));
            var sideUv = ctx.palette.UV("#f7f3ea");
            float drop = yHi - yLo + 0.3f;
            acc.QuadFacing(ctx.pal, pA, pD, pD + Vector3.down * 0.3f, pA + Vector3.down * drop, -t, sideUv, sideUv, sideUv, sideUv);
            acc.QuadFacing(ctx.pal, pB, pC, pC + Vector3.down * 0.3f, pB + Vector3.down * drop, t, sideUv, sideUv, sideUv, sideUv);

            // Shop sign on the fascia band.
            int name = (b.id * 7 + b.color) % CityTextures.ShopNames.Length;
            int col = name % CityTextures.SignCols, srow = name / CityTextures.SignCols;
            float su0 = col / (float)CityTextures.SignCols, su1 = (col + 1f) / CityTextures.SignCols;
            float sv1 = 1f - srow / (float)CityTextures.SignRows, sv0 = 1f - (srow + 1f) / CityTextures.SignRows;
            float sw = Mathf.Min(faceLen - 3f, 7.2f) / 2f, sh = 0.85f;
            // Left-to-right as seen from the street so the text is not mirrored.
            var right = new Vector3(-n.z, 0, n.x);
            var sA = faceC - right * sw + Vector3.up * (y0 + 3.5f) + n * 0.06f;
            var sB = faceC + right * sw + Vector3.up * (y0 + 3.5f) + n * 0.06f;
            acc.QuadFacing(ctx.shopSigns, sA, sA + Vector3.up * sh, sB + Vector3.up * sh, sB, n,
                new Vector2(su0, sv0), new Vector2(su0, sv1), new Vector2(su1, sv1), new Vector2(su1, sv0));
            var bk0 = faceC - t * (sw + 0.1f) + Vector3.up * (y0 + 3.42f);
            var bk1 = faceC + t * (sw + 0.1f) + n * 0.05f + Vector3.up * (y0 + 3.5f + sh + 0.08f);
            acc.BoxFlat(ctx.pal, Vector3.Min(bk0, bk1), Vector3.Max(bk0, bk1), ctx.palette.UV("#3b3f45"));
        }

        /// <summary>Low hedges around a suburban block interior with gaps where house paths reach the sidewalk.</summary>
        static void SuburbHedges(Ctx ctx, Block blk)
        {
            var (ci, cj) = ctx.Chunk(blk);
            var acc = ctx.buildings[ci, cj];
            var green = ctx.palette.UV("#3f7f34");
            var top = ctx.palette.UV("#4c9140");
            float y = CityLayout.CurbHeight, h = 0.85f, t = 0.7f, inset = CityGen.SIDEWALK + 0.45f;
            float x0 = blk.x0 + inset, x1 = blk.x1 - inset, z0 = blk.z0 + inset, z1 = blk.z1 - inset;
            // Gap positions per side: 0 south, 1 north, 2 west, 3 east.
            var gaps = new[] { new List<float>(), new List<float>(), new List<float>(), new List<float>() };
            foreach (var b in ctx.city.buildings)
            {
                if (b.block != blk.index || b.kind != BuildingKind.House) continue;
                var n = RoadSide(b, blk);
                if (n.z < -0.5f) gaps[0].Add(b.x);
                else if (n.z > 0.5f) gaps[1].Add(b.x);
                else if (n.x < -0.5f) gaps[2].Add(b.z);
                else gaps[3].Add(b.z);
            }
            void Segment(bool alongX, float fc, float a, float bnd)
            {
                if (bnd - a < 0.5f) return;
                var min = alongX ? V(a, y, fc - t / 2) : V(fc - t / 2, y, a);
                var max = alongX ? V(bnd, y + h, fc + t / 2) : V(fc + t / 2, y + h, bnd);
                acc.BoxFlat(ctx.pal, min, max, green, 8 | 4);
                acc.FloorRectFlat(ctx.pal, min.x, min.z, max.x, max.z, y + h, top);
            }
            void Run(bool alongX, float fixedCoord, float a0, float a1, List<float> cuts)
            {
                cuts.Sort();
                float s = a0;
                foreach (var cpos in cuts)
                {
                    Segment(alongX, fixedCoord, s, cpos - 1.4f);
                    s = cpos + 1.4f;
                }
                Segment(alongX, fixedCoord, s, a1);
            }
            Run(true, z0, x0, x1, gaps[0]);
            Run(true, z1, x0, x1, gaps[1]);
            Run(false, x0, z0 + t / 2, z1 - t / 2, gaps[2]);
            Run(false, x1, z0 + t / 2, z1 - t / 2, gaps[3]);
        }
        static void House(Ctx ctx, MeshAccumulator acc, Building b, Block blk, Rng rng)
        {
            string tint = HouseTints[b.color % HouseTints.Length];
            float y0 = CityLayout.CurbHeight - 0.05f, top = y0 + b.h;
            float x0 = b.x - b.w / 2, x1 = b.x + b.w / 2, z0 = b.z - b.d / 2, z1 = b.z + b.d / 2;
            Mass(ctx, acc, x0, z0, x1, z1, y0, top, FacadeKind.House, tint, -1, rng);
            // Plinth.
            acc.BoxFlat(ctx.pal, V(x0 - 0.06f, y0, z0 - 0.06f), V(x1 + 0.06f, y0 + 0.45f, z1 + 0.06f), ctx.palette.UV("#9a948a"), 8);
            GableRoof(ctx, acc, b, top, tint, rng);

            // Front door, step, path to the sidewalk and a mailbox.
            var n = RoadSide(b, blk);
            var t = new Vector3(n.z, 0, -n.x);
            float half = Mathf.Abs(n.x) > 0.5f ? b.w / 2f : b.d / 2f;
            var face = V(b.x, 0, b.z) + n * half;
            var doorUv = ctx.palette.UV(DoorColors[b.variant % DoorColors.Length]);
            var white = ctx.palette.UV("#f4f4f0");
            var lo = face - t * 0.7f + n * 0.0f + Vector3.up * (y0 + 0.4f);
            acc.BoxFlat(ctx.pal, Vector3.Min(lo, face + t * 0.7f + n * 0.12f + Vector3.up * (y0 + 2.75f)), Vector3.Max(lo, face + t * 0.7f + n * 0.12f + Vector3.up * (y0 + 2.75f)), white);
            var dl = face - t * 0.52f + Vector3.up * (y0 + 0.45f);
            var dh = face + t * 0.52f + n * 0.16f + Vector3.up * (y0 + 2.6f);
            acc.BoxFlat(ctx.pal, Vector3.Min(dl, dh), Vector3.Max(dl, dh), doorUv);
            var sl = face - t * 0.9f + Vector3.up * (CityLayout.CurbHeight);
            var sh = face + t * 0.9f + n * 1.0f + Vector3.up * (y0 + 0.42f);
            acc.BoxFlat(ctx.pal, Vector3.Min(sl, sh), Vector3.Max(sl, sh), ctx.palette.UV("#bdb7ab"), 8);
            // Path straight out to the sidewalk edge.
            float inner0 = blk.x0 + CityGen.SIDEWALK, inner1 = blk.x1 - CityGen.SIDEWALK, innerZ0 = blk.z0 + CityGen.SIDEWALK, innerZ1 = blk.z1 - CityGen.SIDEWALK;
            var start = face + n * 1.0f;
            Vector3 end;
            if (n.x > 0.5f) end = V(inner1, 0, start.z);
            else if (n.x < -0.5f) end = V(inner0, 0, start.z);
            else if (n.z > 0.5f) end = V(start.x, 0, innerZ1);
            else end = V(start.x, 0, innerZ0);
            if (Vector3.Dot(end - start, n) > 0.2f)
            {
                var pmin = Vector3.Min(start - t * 0.65f, end + t * 0.65f);
                var pmax = Vector3.Max(start - t * 0.65f, end + t * 0.65f);
                acc.FloorRect(ctx.pavers, pmin.x, pmin.z, pmax.x, pmax.z, CityLayout.CurbHeight + 0.012f, 4f);
                var mb = end - n * 0.6f + t * 0.95f;
                Shapes.Box(acc, ctx.pal, mb + Vector3.up * (CityLayout.CurbHeight + 0.5f), V(0.08f, 1f, 0.08f), ctx.palette.UV("#4a4f55"));
                Shapes.Box(acc, ctx.pal, mb + Vector3.up * (CityLayout.CurbHeight + 1.08f), V(0.3f, 0.25f, 0.45f), ctx.palette.UV(rng.Pick(new[] { "#2f6fb7", "#d9443a", "#2e9b57", "#333333" })));
            }
        }

        static void GableRoof(Ctx ctx, MeshAccumulator acc, Building b, float top, string wallTint, Rng rng)
        {
            bool alongX = b.w >= b.d;
            var R = alongX ? Vector3.right : Vector3.forward;
            var A = alongX ? Vector3.forward : Vector3.right;
            float halfLen = (alongX ? b.w : b.d) / 2f, halfW = (alongX ? b.d : b.w) / 2f;
            float L = halfLen + 0.35f, W = halfW + 0.45f;
            float rh = Mathf.Min(b.w, b.d) * 0.36f;
            float slope = rh / halfW;
            float eaveY = top - slope * (W - halfW);
            var c = V(b.x, 0, b.z);
            var roof = ctx.RoofTiles(RoofTints[b.variant % RoofTints.Length]);
            var under = ctx.palette.UV("#e8e4dc");
            var fascia = ctx.palette.UV("#f6f4ef");
            float slopeLen = Mathf.Sqrt(W * W + (rh + slope * (W - halfW)) * (rh + slope * (W - halfW)));
            foreach (float s in new[] { -1f, 1f })
            {
                var e0 = c + A * (s * W) - R * L + Vector3.up * eaveY;
                var e1 = c + A * (s * W) + R * L + Vector3.up * eaveY;
                var r0 = c - R * L + Vector3.up * (top + rh);
                var r1 = c + R * L + Vector3.up * (top + rh);
                var outward = A * s + Vector3.up;
                float uL = L * 2f / 3f, vS = slopeLen / 3f;
                acc.QuadFacing(roof, e0, r0, r1, e1, outward, new Vector2(0, 0), new Vector2(0, vS), new Vector2(uL, vS), new Vector2(uL, 0));
                acc.QuadFacing(ctx.pal, e0, r0, r1, e1, -outward, under, under, under, under);
                // Fascia boards along the eave.
                acc.QuadFacing(ctx.pal, e0, e1, e1 + Vector3.down * 0.2f, e0 + Vector3.down * 0.2f, A * s, fascia, fascia, fascia, fascia);
            }
            foreach (float e in new[] { -1f, 1f })
            {
                // Gable wall triangle (facade texture) and rake fascia.
                var g0 = c + R * (e * halfLen) - A * halfW + Vector3.up * top;
                var g1 = c + R * (e * halfLen) + A * halfW + Vector3.up * top;
                var gt = c + R * (e * halfLen) + Vector3.up * (top + rh);
                var mat = ctx.Facade(FacadeKind.House, wallTint);
                var tile = CityTextures.FacadeTile(FacadeKind.House);
                float ft = CityTextures.FacadeTiles;
                Vector2 Uv(Vector3 p) => new Vector2(Vector3.Dot(p - c, A) / tile.x / ft, (p.y - top) / tile.y / ft + 0.5f / ft);
                var nrm = R * e;
                if (Vector3.Dot(Vector3.Cross(gt - g0, g1 - g0), nrm) < 0) acc.Tri(mat, g0, g1, gt, Uv(g0), Uv(g1), Uv(gt));
                else acc.Tri(mat, g0, gt, g1, Uv(g0), Uv(gt), Uv(g1));
                foreach (float s in new[] { -1f, 1f })
                {
                    var eo = c + R * (e * L) + A * (s * W) + Vector3.up * eaveY;
                    var ro = c + R * (e * L) + Vector3.up * (top + rh);
                    acc.QuadFacing(ctx.pal, eo, ro, ro + Vector3.down * 0.2f, eo + Vector3.down * 0.2f, R * e, fascia, fascia, fascia, fascia);
                }
            }
            // Chimney.
            var chim = c + R * (halfLen * 0.45f * (rng.Chance(0.5) ? 1 : -1)) + A * (halfW * 0.35f);
            float chTop = top + rh * 0.85f + 0.9f;
            acc.BoxFlat(ctx.pal, V(chim.x - 0.4f, top - 0.3f, chim.z - 0.4f), V(chim.x + 0.4f, chTop, chim.z + 0.4f), ctx.palette.UV("#8a6f60"), 8);
            acc.BoxFlat(ctx.pal, V(chim.x - 0.5f, chTop, chim.z - 0.5f), V(chim.x + 0.5f, chTop + 0.15f, chim.z + 0.5f), ctx.palette.UV("#6d5a4e"));
        }

        static void Warehouse(Ctx ctx, MeshAccumulator acc, Building b, Rng rng)
        {
            string tint = WarehouseTints[b.color % WarehouseTints.Length];
            float y0 = CityLayout.CurbHeight - 0.05f, top = y0 + b.h;
            float x0 = b.x - b.w / 2, x1 = b.x + b.w / 2, z0 = b.z - b.d / 2, z1 = b.z + b.d / 2;
            Mass(ctx, acc, x0, z0, x1, z1, y0, top, FacadeKind.Warehouse, tint, -1, rng);
            FlatRoof(ctx, acc, x0, z0, x1, z1, top, 0.5f, ctx.palette.UV(Darker(tint, 0.7f)));
            var glass = ctx.palette.UV("#9fc3d8");
            int strips = Mathf.Max(2, Mathf.RoundToInt(b.w / 14f));
            for (int k = 0; k < strips; k++)
            {
                float sx = x0 + b.w * (k + 0.5f) / strips;
                acc.BoxFlat(ctx.pal, V(sx - 1.2f, top, z0 + b.d * 0.2f), V(sx + 1.2f, top + 0.6f, z1 - b.d * 0.2f), glass, 8);
            }
            RoofUnits(ctx, acc, b.x, b.z, b.w, b.d, top, rng.Int(1, 2), rng);
            // A loading dock awning on the south side.
            acc.BoxFlat(ctx.pal, V(b.x - 8, y0 + 5.6f, z0 - 2.5f), V(b.x + 8, y0 + 5.85f, z0), ctx.palette.UV("#6b7279"));
        }

        static void Station(Ctx ctx, MeshAccumulator acc, Building b, Rng rng)
        {
            var role = b.kind == BuildingKind.Police ? Role.Police : b.kind == BuildingKind.Fire ? Role.Fire : Role.Medic;
            var st = ctx.city.StationFor(role);
            string tint = role == Role.Police ? "#dfe7f5" : role == Role.Fire ? "#f3ddd2" : "#f4f7f6";
            string accent = role == Role.Police ? "#1f4fd1" : role == Role.Fire ? "#c0392b" : "#17a05d";
            float y0 = CityLayout.CurbHeight - 0.05f, top = y0 + b.h;
            float x0 = b.x - b.w / 2, x1 = b.x + b.w / 2, z0 = b.z - b.d / 2, z1 = b.z + b.d / 2;
            var accentUv = ctx.palette.UV(accent);
            var white = ctx.palette.UV("#fbfbfb");
            var dark = ctx.palette.UV("#2b3640");
            var glass = ctx.palette.UV("#7d9cb6");

            Mass(ctx, acc, x0, z0, x1, z1, y0, top, FacadeKind.Station, tint, 4, rng);
            FlatRoof(ctx, acc, x0, z0, x1, z1, top, 1.0f, accentUv);
            // Accent band below the parapet.
            acc.BoxFlat(ctx.pal, V(x0 - 0.05f, top - 1.3f, z0 - 0.05f), V(x1 + 0.05f, top - 0.5f, z1 + 0.05f), accentUv, 4 | 8);

            float front = z0;
            // Sign above the entrance.
            float sw = role == Role.Fire ? 8f : 7f, sh = sw / 4f;
            float sy = role == Role.Medic ? top - 5.5f : top - sh * 2f - 1.3f;
            var sA = V(b.x - sw, sy, front - 0.1f);
            acc.QuadFacing(ctx.stationSign[role], sA, sA + Vector3.up * sh * 2f, V(b.x + sw, sy + sh * 2f, front - 0.1f), V(b.x + sw, sy, front - 0.1f), Vector3.back,
                new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
            acc.BoxFlat(ctx.pal, V(b.x - sw - 0.15f, sy - 0.15f, front - 0.09f), V(b.x + sw + 0.15f, sy + sh * 2f + 0.15f, front), white);

            // Entrance doors with a canopy.
            float ex = st.entrance.x;
            acc.BoxFlat(ctx.pal, V(ex - 2.3f, y0, front - 0.12f), V(ex + 2.3f, y0 + 3.2f, front), white);
            acc.BoxFlat(ctx.pal, V(ex - 2.0f, y0 + 0.05f, front - 0.16f), V(ex + 2.0f, y0 + 2.9f, front - 0.1f), glass);
            acc.BoxFlat(ctx.pal, V(ex - 0.04f, y0 + 0.05f, front - 0.2f), V(ex + 0.04f, y0 + 2.9f, front - 0.1f), dark);
            acc.BoxFlat(ctx.pal, V(ex - 4.5f, y0 + 3.6f, front - 4f), V(ex + 4.5f, y0 + 3.95f, front), accentUv);
            foreach (float px in new[] { -4.1f, 4.1f })
                Shapes.Cylinder(acc, ctx.pal, V(ex + px, y0, front - 3.6f), 0.14f, 0.14f, 3.6f, 8, white);

            switch (role)
            {
                case Role.Fire:
                {
                    // Three big red garage doors and a hose-drying tower.
                    for (int k = 0; k < 3; k++)
                    {
                        float dx = b.x + 11f + k * 10f;
                        acc.BoxFlat(ctx.pal, V(dx - 3.9f, y0, front - 0.14f), V(dx + 3.9f, y0 + 6.6f, front), white);
                        acc.BoxFlat(ctx.pal, V(dx - 3.5f, y0 + 0.02f, front - 0.2f), V(dx + 3.5f, y0 + 6.2f, front - 0.12f), ctx.palette.UV("#b3261e"));
                        for (int p = 1; p < 6; p++)
                            acc.BoxFlat(ctx.pal, V(dx - 3.5f, y0 + p * 1.03f, front - 0.23f), V(dx + 3.5f, y0 + p * 1.03f + 0.07f, front - 0.19f), ctx.palette.UV("#8f1d17"));
                        acc.BoxFlat(ctx.pal, V(dx - 3.0f, y0 + 3.9f, front - 0.24f), V(dx + 3.0f, y0 + 4.8f, front - 0.2f), ctx.palette.UV("#c9dbe8"));
                    }
                    float tx = x0 + 6f, tz = z1 - 7f;
                    Mass(ctx, acc, tx - 3.5f, tz - 3.5f, tx + 3.5f, tz + 3.5f, top - 1f, top + 9f, FacadeKind.Station, "#f3ddd2", -1, rng);
                    FlatRoof(ctx, acc, tx - 3.5f, tz - 3.5f, tx + 3.5f, tz + 3.5f, top + 9f, 0.8f, accentUv);
                    // Siren / beacon on the roof.
                    acc.BoxFlat(ctx.signGlow, V(tx - 0.4f, top + 9.8f, tz - 0.4f), V(tx + 0.4f, top + 10.4f, tz + 0.4f), ctx.palette.UV("#ff3b30"));
                    break;
                }
                case Role.Police:
                {
                    // Blue lamp over the door and a flag pole.
                    acc.BoxFlat(ctx.signGlow, V(ex - 0.45f, y0 + 4.0f, front - 0.9f), V(ex + 0.45f, y0 + 4.8f, front - 0.3f), ctx.palette.UV("#4f8cff"));
                    float fx = x0 + 6f, fz = front - 6f;
                    Shapes.Cylinder(acc, ctx.pal, V(fx, y0, fz), 0.3f, 0.3f, 0.3f, 10, ctx.palette.UV("#bdb7ab"));
                    Shapes.Cylinder(acc, ctx.pal, V(fx, y0 + 0.3f, fz), 0.08f, 0.06f, 11f, 8, ctx.palette.UV("#d0d4d8"));
                    acc.BoxFlat(ctx.pal, V(fx + 0.08f, y0 + 9.4f, fz - 0.02f), V(fx + 2.8f, y0 + 11f, fz + 0.02f), accentUv);
                    acc.BoxFlat(ctx.pal, V(fx + 0.08f, y0 + 9.9f, fz - 0.03f), V(fx + 2.8f, y0 + 10.5f, fz + 0.03f), ctx.palette.UV("#f1c40f"));
                    break;
                }
                default:
                {
                    // Helipad on the roof and an ambulance bay canopy.
                    float hs = 9f;
                    acc.QuadFacing(ctx.helipad, V(b.x + 14 - hs, top + 0.03f, b.z - hs), V(b.x + 14 - hs, top + 0.03f, b.z + hs), V(b.x + 14 + hs, top + 0.03f, b.z + hs), V(b.x + 14 + hs, top + 0.03f, b.z - hs),
                        Vector3.up, new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
                    float bx = st.vehicle.x;
                    acc.BoxFlat(ctx.pal, V(bx - 5.5f, y0 + 4.2f, front - 7f), V(bx + 5.5f, y0 + 4.6f, front), white);
                    foreach (float px in new[] { -5.1f, 5.1f })
                        Shapes.Cylinder(acc, ctx.pal, V(bx + px, y0, front - 6.6f), 0.16f, 0.16f, 4.2f, 8, white);
                    // Big green cross on the facade.
                    acc.BoxFlat(ctx.signGlow, V(x0 + 6f, top - 9.5f, front - 0.12f), V(x0 + 10f, top - 8.2f, front), accentUv);
                    acc.BoxFlat(ctx.signGlow, V(x0 + 7.35f, top - 10.85f, front - 0.12f), V(x0 + 8.65f, top - 6.85f, front), accentUv);
                    break;
                }
            }

            // Painted parking box for the service vehicle.
            var v = st.vehicle;
            var yellow = ctx.palette.UV("#f2c230");
            float hw = role == Role.Fire ? 2.6f : 1.8f, hl = role == Role.Fire ? 6.2f : 3.6f;
            float py = CityLayout.CurbHeight + 0.012f;
            var (ci, cj) = ctx.ChunkAt(v.x, v.z);
            var g = ctx.ground[ci, cj];
            g.FloorRectFlat(ctx.pal, v.x - hw, v.z - hl, v.x - hw + 0.15f, v.z + hl, py, yellow);
            g.FloorRectFlat(ctx.pal, v.x + hw - 0.15f, v.z - hl, v.x + hw, v.z + hl, py, yellow);
            g.FloorRectFlat(ctx.pal, v.x - hw + 0.15f, v.z + hl - 0.15f, v.x + hw - 0.15f, v.z + hl, py, yellow);

            // Visitor parking stalls along the south edge of the apron, clear of the vehicle's exit.
            var stallWhite = ctx.palette.UV("#eeeeea");
            var blk = ctx.city.blocks[b.block];
            float sz0 = blk.z0 + CityGen.SIDEWALK + 1.5f, sz1 = sz0 + 5.5f;
            float ix0 = blk.x0 + CityGen.SIDEWALK + 3f, ix1 = blk.x1 - CityGen.SIDEWALK - 3f;
            for (float x = ix0; x <= ix1; x += 2.7f)
            {
                if (Mathf.Abs(x - v.x) < 9f) continue;
                g.FloorRectFlat(ctx.pal, x - 0.06f, sz0, x + 0.06f, sz1, py, stallWhite);
            }
        }
    }
}
