using System.Collections.Generic;
using RescueCity.Core;
using RescueCity.World;
using UnityEngine;

namespace RescueCity.UI
{
    /// <summary>Renders the generated city once into a Texture2D (roads, district-coloured blocks, buildings, parks, water).</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class CityMapRenderer
    {
        public const float DefaultPixelsPerMeter = 1.25f;

        static readonly Dictionary<(int seed, float ppm), Texture2D> Cache = new Dictionary<(int, float), Texture2D>();

        static readonly Color32 Grass = C("#6fae55");
        static readonly Color32 Water = C("#3f8fc4");
        static readonly Color32 WaterEdge = C("#7fc0e6");
        static readonly Color32 Quay = C("#bdb8ad");
        static readonly Color32 Road = C("#4a5368");
        static readonly Color32 Sidewalk = C("#dcd8cf");
        static readonly Color32 Tree = C("#3c8a39");
        static readonly Color32 Pond = C("#4fa3d9");
        static readonly Color32 Shadow = new Color32(20, 26, 40, 70);
        static readonly Color32 CenterLine = new Color32(255, 214, 90, 110);

        static Color32 C(string hex) => RoleInfo.Hex(hex);

        public static Color32 DistrictColor(District d) => d switch
        {
            District.Downtown => C("#e6e1d6"),
            District.Commercial => C("#efdcc2"),
            District.Suburbs => C("#93c873"),
            District.Park => C("#7cc35c"),
            District.Industrial => C("#b9b5ab"),
            _ => C("#aeaaa0"),
        };

        public static Color32 BuildingColor(BuildingKind k) => k switch
        {
            BuildingKind.Police => RoleInfo.Police,
            BuildingKind.Fire => RoleInfo.Fire,
            BuildingKind.Hospital => RoleInfo.Medic,
            BuildingKind.Tower => C("#8fa6c6"),
            BuildingKind.Office => C("#a7b5cc"),
            BuildingKind.Shop => C("#e9b98e"),
            BuildingKind.House => C("#f1c6a0"),
            _ => C("#c4bfb4"),
        };

        /// <summary>Cached per seed and resolution; textures survive scene reloads.</summary>
        public static Texture2D GetOrRender(City city, float pixelsPerMeter = DefaultPixelsPerMeter)
        {
            var key = (city.seed, pixelsPerMeter);
            if (Cache.TryGetValue(key, out var tex) && tex) return tex;
            tex = Render(city, pixelsPerMeter);
            Cache[key] = tex;
            return tex;
        }

        public static Texture2D Render(City city, float pixelsPerMeter = DefaultPixelsPerMeter)
        {
            var proj = new MapProjection(pixelsPerMeter);
            var canvas = new Canvas(proj.Width, proj.Height);
            float k = pixelsPerMeter;

            canvas.Fill(Grass);
            // Water and quay south of the city.
            var waterTop = proj.WorldToMap(0, CityGen.WATER_Z).y;
            canvas.Rect(0, waterTop, canvas.W, canvas.H, Water);
            canvas.Rect(0, waterTop, canvas.W, waterTop + 3 * k, WaterEdge);
            var quayTop = proj.WorldToMap(0, CityGen.CITY_MIN).y;
            canvas.Rect(0, quayTop, canvas.W, waterTop, Quay);

            // Road surface under the whole grid, blocks on top.
            var a = proj.WorldToMap(CityGen.CITY_MIN, CityGen.CITY_MAX);
            var b = proj.WorldToMap(CityGen.CITY_MAX, CityGen.CITY_MIN);
            canvas.Rect(a.x, a.y, b.x, b.y, Road);

            foreach (var bl in city.blocks)
            {
                var p0 = proj.WorldToMap(bl.x0, bl.z1);
                var p1 = proj.WorldToMap(bl.x1, bl.z0);
                canvas.Rect(p0.x, p0.y, p1.x, p1.y, Sidewalk);
                Color32 inner = DistrictColor(bl.district);
                if (bl.hasSpecial) inner = Color32.Lerp(RoleInfo.ColorOf(bl.special), new Color32(255, 255, 255, 255), 0.72f);
                float inset = CityGen.SIDEWALK * k;
                canvas.Rect(p0.x + inset, p0.y + inset, p1.x - inset, p1.y - inset, inner);
                if (bl.hasPond)
                {
                    var pp = proj.WorldToMap(bl.pond.x, bl.pond.z);
                    canvas.Circle(pp.x, pp.y, (bl.pond.r + 1.5f) * k, WaterEdge);
                    canvas.Circle(pp.x, pp.y, bl.pond.r * k, Pond);
                }
            }

            // Dashed centre lines.
            for (int i = 0; i <= CityGen.GRID; i++)
            {
                float rp = CityGen.RoadPos(i);
                for (float t = CityGen.CITY_MIN; t < CityGen.CITY_MAX; t += 12f)
                {
                    var v0 = proj.WorldToMap(rp - 0.4f, t + 6f);
                    var v1 = proj.WorldToMap(rp + 0.4f, t);
                    canvas.Rect(v0.x, v0.y, v1.x, v1.y, CenterLine, true);
                    var h0 = proj.WorldToMap(t, rp + 0.4f);
                    var h1 = proj.WorldToMap(t + 6f, rp - 0.4f);
                    canvas.Rect(h0.x, h0.y, h1.x, h1.y, CenterLine, true);
                }
            }

            foreach (var bd in city.buildings)
            {
                var p0 = proj.WorldToMap(bd.x - bd.w / 2, bd.z + bd.d / 2);
                var p1 = proj.WorldToMap(bd.x + bd.w / 2, bd.z - bd.d / 2);
                float sh = Mathf.Clamp(bd.h * 0.06f, 1.2f, 4f) * k;
                canvas.Rect(p0.x + sh, p0.y + sh, p1.x + sh, p1.y + sh, Shadow, true);
                var col = BuildingColor(bd.kind);
                canvas.Rect(p0.x, p0.y, p1.x, p1.y, col);
                // Roof highlight for a little depth.
                var hi = Color32.Lerp(col, new Color32(255, 255, 255, 255), 0.25f);
                float e = Mathf.Max(1f, 1.2f * k);
                canvas.Rect(p0.x + e, p0.y + e, p1.x - e, p1.y - e, hi);
            }

            foreach (var t in city.trees)
            {
                var p = proj.WorldToMap(t.x, t.z);
                canvas.Circle(p.x, p.y, 2.2f * t.s * k, Tree);
            }

            var tex = new Texture2D(canvas.W, canvas.H, TextureFormat.RGBA32, true)
            {
                name = $"CityMap_{city.seed}",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
            };
            tex.SetPixels32(canvas.Px);
            tex.Apply(true, true);
            return tex;
        }

        /// <summary>Simple software raster in map pixels (y down), stored bottom-up for Texture2D.</summary>
        sealed class Canvas
        {
            public readonly int W, H;
            public readonly Color32[] Px;

            public Canvas(int w, int h)
            {
                W = w;
                H = h;
                Px = new Color32[w * h];
            }

            public void Fill(Color32 c)
            {
                for (int i = 0; i < Px.Length; i++) Px[i] = c;
            }

            void Put(int x, int y, Color32 c, float cover)
            {
                if (x < 0 || y < 0 || x >= W || y >= H) return;
                int idx = (H - 1 - y) * W + x;
                float a = c.a / 255f * cover;
                if (a >= 0.999f)
                {
                    Px[idx] = new Color32(c.r, c.g, c.b, 255);
                    return;
                }
                var d = Px[idx];
                Px[idx] = new Color32((byte)(d.r + (c.r - d.r) * a), (byte)(d.g + (c.g - d.g) * a), (byte)(d.b + (c.b - d.b) * a), 255);
            }

            public void Rect(float x0, float y0, float x1, float y1, Color32 c, bool blend = false)
            {
                if (x1 < x0) (x0, x1) = (x1, x0);
                if (y1 < y0) (y0, y1) = (y1, y0);
                int ix0 = Mathf.Max(0, Mathf.RoundToInt(x0)), ix1 = Mathf.Min(W, Mathf.RoundToInt(x1));
                int iy0 = Mathf.Max(0, Mathf.RoundToInt(y0)), iy1 = Mathf.Min(H, Mathf.RoundToInt(y1));
                if (ix1 <= ix0 && x1 - x0 > 0.3f) ix1 = Mathf.Min(W, ix0 + 1);
                if (iy1 <= iy0 && y1 - y0 > 0.3f) iy1 = Mathf.Min(H, iy0 + 1);
                for (int y = iy0; y < iy1; y++)
                for (int x = ix0; x < ix1; x++)
                    if (blend || c.a < 255) Put(x, y, c, 1f);
                    else Px[(H - 1 - y) * W + x] = c;
            }

            public void Circle(float cx, float cy, float r, Color32 c)
            {
                int x0 = Mathf.FloorToInt(cx - r - 1), x1 = Mathf.CeilToInt(cx + r + 1);
                int y0 = Mathf.FloorToInt(cy - r - 1), y1 = Mathf.CeilToInt(cy + r + 1);
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
                    float cover = Mathf.Clamp01(r - d + 0.5f);
                    if (cover > 0) Put(x, y, c, cover);
                }
            }
        }
    }
}
