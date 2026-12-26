using System.Collections.Generic;
using UnityEngine;

namespace RescueCity.CityWorld
{
    /// <summary>
    /// Flat-colour atlas: geometry that only needs a solid colour points its uvs at a palette cell, so many
    /// differently coloured parts share one material (URP Lit ignores vertex colours).
    /// </summary>
    public sealed class Palette
    {
        public const int Cells = 16;
        const int CellPx = 4;
        readonly Dictionary<Color32, int> _map = new Dictionary<Color32, int>();
        readonly List<Color32> _colors = new List<Color32>();
        public readonly Texture2D Texture;

        public Palette()
        {
            Texture = new Texture2D(Cells * CellPx, Cells * CellPx, TextureFormat.RGBA32, false, false)
            {
                name = "city-palette", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
            };
        }

        public Vector2 UV(Color c)
        {
            Color32 k = c;
            k.a = 255;
            if (!_map.TryGetValue(k, out int i))
            {
                i = _colors.Count;
                if (i >= Cells * Cells)
                {
                    Debug.LogWarning("[CityWorld] Palette full; reusing last colour.");
                    i = Cells * Cells - 1;
                }
                else
                {
                    _colors.Add(k);
                    _map[k] = i;
                }
            }
            return new Vector2((i % Cells + 0.5f) / Cells, (i / Cells + 0.5f) / Cells);
        }

        public Vector2 UV(string hex) => UV(CityTextures.Hex(hex));

        /// <summary>Uploads the colours used so far.</summary>
        public void Apply()
        {
            var px = new Color32[Texture.width * Texture.height];
            for (int i = 0; i < _colors.Count; i++)
            {
                int cx = i % Cells, cy = i / Cells;
                for (int y = 0; y < CellPx; y++)
                for (int x = 0; x < CellPx; x++)
                    px[(cy * CellPx + y) * Texture.width + cx * CellPx + x] = _colors[i];
            }
            Texture.SetPixels32(px);
            Texture.Apply(false, false);
        }
    }

    /// <summary>Creates URP Lit materials from template assets (so required shader variants ship in builds).</summary>
    public sealed class MaterialFactory
    {
        public readonly List<Material> Created = new List<Material>();
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int Smoothness = Shader.PropertyToID("_Smoothness");
        static readonly int Metallic = Shader.PropertyToID("_Metallic");
        static readonly int BumpMap = Shader.PropertyToID("_BumpMap");
        static readonly int BumpScale = Shader.PropertyToID("_BumpScale");
        static readonly int EmissionMap = Shader.PropertyToID("_EmissionMap");
        public static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        static Material Template(bool normal, bool emission)
        {
            string name = "CityWorld/CityLit" + (normal ? "Normal" : "") + (emission ? "Emission" : "");
            var t = Resources.Load<Material>(name);
            if (t) return t;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) shader = Shader.Find("Standard");
            var m = new Material(shader);
            m.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            m.SetFloat("_SmoothnessTextureChannel", 1f);
            if (normal) m.EnableKeyword("_NORMALMAP");
            if (emission) m.EnableKeyword("_EMISSION");
            return m;
        }

        public Material Make(string name, Texture2D albedo, Color tint, float smoothness = 0.2f, Texture2D normal = null, float bump = 1f,
            Texture2D emission = null, Color? emissionColor = null, float metallic = 0f, bool instancing = false)
        {
            bool emissive = emission != null || emissionColor.HasValue;
            var m = new Material(Template(normal != null, emissive)) { name = name, enableInstancing = instancing };
            if (albedo) m.SetTexture(BaseMap, albedo);
            m.SetColor(BaseColor, tint);
            m.SetFloat(Smoothness, smoothness);
            m.SetFloat(Metallic, metallic);
            if (normal)
            {
                m.SetTexture(BumpMap, normal);
                m.SetFloat(BumpScale, bump);
            }
            if (emissive)
            {
                if (emission) m.SetTexture(EmissionMap, emission);
                m.SetColor(EmissionColor, emissionColor ?? Color.black);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeIndirectEmission;
            }
            Created.Add(m);
            return m;
        }
    }

    /// <summary>Procedural primitive helpers writing into a <see cref="MeshAccumulator"/>.</summary>
    public static class Shapes
    {
        /// <summary>Faceted (frustum) cylinder standing on <paramref name="basePos"/>.</summary>
        public static void Cylinder(MeshAccumulator acc, Material m, Vector3 basePos, float r0, float r1, float h, int sides, Vector2 uv,
            bool capTop = true, bool capBottom = false, Matrix4x4? xf = null)
        {
            var M = xf ?? Matrix4x4.identity;
            for (int s = 0; s < sides; s++)
            {
                float a0 = s * Mathf.PI * 2f / sides, a1 = (s + 1) * Mathf.PI * 2f / sides;
                var d0 = new Vector3(Mathf.Sin(a0), 0, Mathf.Cos(a0));
                var d1 = new Vector3(Mathf.Sin(a1), 0, Mathf.Cos(a1));
                var b0 = M.MultiplyPoint3x4(basePos + d0 * r0);
                var b1 = M.MultiplyPoint3x4(basePos + d1 * r0);
                var t0 = M.MultiplyPoint3x4(basePos + d0 * r1 + Vector3.up * h);
                var t1 = M.MultiplyPoint3x4(basePos + d1 * r1 + Vector3.up * h);
                // Outward face, seen from outside: b1 (left) ... clockwise: b1, t1, t0, b0
                if (r0 > 0 || r1 > 0) acc.Quad(m, b1, t1, t0, b0, uv);
                var top = M.MultiplyPoint3x4(basePos + Vector3.up * h);
                var bot = M.MultiplyPoint3x4(basePos);
                if (capTop && r1 > 0) acc.Tri(m, top, t0, t1, uv, uv, uv);
                if (capBottom && r0 > 0) acc.Tri(m, bot, b1, b0, uv, uv, uv);
            }
        }

        /// <summary>Box given by center/size with an optional transform, constant uv.</summary>
        public static void Box(MeshAccumulator acc, Material m, Vector3 center, Vector3 size, Vector2 uv, Matrix4x4? xf = null)
        {
            var M = (xf ?? Matrix4x4.identity) * Matrix4x4.TRS(center, Quaternion.identity, size);
            var p = new Vector3[8];
            for (int i = 0; i < 8; i++) p[i] = M.MultiplyPoint3x4(Corners[i]);
            acc.Quad(m, p[0], p[3], p[2], p[1], uv);
            acc.Quad(m, p[5], p[6], p[7], p[4], uv);
            acc.Quad(m, p[4], p[7], p[3], p[0], uv);
            acc.Quad(m, p[1], p[2], p[6], p[5], uv);
            acc.Quad(m, p[3], p[7], p[6], p[2], uv);
            acc.Quad(m, p[4], p[0], p[1], p[5], uv);
        }

        static readonly Vector3[] Corners =
        {
            new Vector3(-.5f, -.5f, -.5f), new Vector3(.5f, -.5f, -.5f), new Vector3(.5f, .5f, -.5f), new Vector3(-.5f, .5f, -.5f),
            new Vector3(-.5f, -.5f, .5f), new Vector3(.5f, -.5f, .5f), new Vector3(.5f, .5f, .5f), new Vector3(-.5f, .5f, .5f),
        };

        /// <summary>Low-poly blob (subdivided octahedron) with jittered radius; smooth-ish normals by flat faces.</summary>
        public static void Blob(MeshAccumulator acc, Material m, Vector3 center, Vector3 radius, int subdiv, int seed, float jitter, Vector2 uv)
        {
            var tris = new List<(Vector3, Vector3, Vector3)>
            {
                (Vector3.up, Vector3.forward, Vector3.right), (Vector3.up, Vector3.right, Vector3.back),
                (Vector3.up, Vector3.back, Vector3.left), (Vector3.up, Vector3.left, Vector3.forward),
                (Vector3.down, Vector3.right, Vector3.forward), (Vector3.down, Vector3.back, Vector3.right),
                (Vector3.down, Vector3.left, Vector3.back), (Vector3.down, Vector3.forward, Vector3.left),
            };
            for (int s = 0; s < subdiv; s++)
            {
                var next = new List<(Vector3, Vector3, Vector3)>(tris.Count * 4);
                foreach (var (a, b, c) in tris)
                {
                    var ab = (a + b).normalized;
                    var bc = (b + c).normalized;
                    var ca = (c + a).normalized;
                    next.Add((a, ab, ca));
                    next.Add((ab, b, bc));
                    next.Add((ca, bc, c));
                    next.Add((ab, bc, ca));
                }
                tris = next;
            }
            Vector3 P(Vector3 d)
            {
                float n = 1f + (Noise.Hash(Mathf.RoundToInt(d.x * 1000), Mathf.RoundToInt(d.y * 1000) + Mathf.RoundToInt(d.z * 777), seed) - 0.5f) * 2f * jitter;
                return center + Vector3.Scale(d * n, radius);
            }
            foreach (var (a, b, c) in tris) acc.Tri(m, P(a), P(b), P(c), uv, uv, uv);
        }
    }
}
