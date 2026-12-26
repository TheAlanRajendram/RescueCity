using System;
using System.Collections.Generic;
using UnityEngine;

namespace RescueCity.Vehicles.Visuals
{
    /// <summary>
    /// Generates side livery decals ("POLICE", "FIRE RESCUE", "AMBULANCE", city bus) at runtime:
    /// stripes are painted into pixels, text is drawn with the built-in font through GL into a RenderTexture and read back.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class LiveryTextures
    {
        static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();

        public const string Police = "police", Fire = "fire", Ambulance = "ambulance", Bus = "bus";

        /// <summary>Width/height ratio of the decal quad each livery is designed for.</summary>
        public static float Aspect(string kind) => kind == Fire ? 5.0f : kind == Ambulance ? 2.0f : kind == Bus ? 5.0f : 3.6f;

        public static Texture2D Get(string kind)
        {
            if (Cache.TryGetValue(kind, out var t) && t) return t;
            t = Build(kind);
            Cache[kind] = t;
            return t;
        }

        static Texture2D Build(string kind)
        {
            const int W = 1024;
            int H = Mathf.RoundToInt(W / Aspect(kind) / 4f) * 4;
            var px = new Color32[W * H];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 0);
            void Rect(float y0, float y1, Color c, float x0 = 0, float x1 = 1)
            {
                int ya = Mathf.Clamp(Mathf.RoundToInt(y0 * H), 0, H), yb = Mathf.Clamp(Mathf.RoundToInt(y1 * H), 0, H);
                int xa = Mathf.Clamp(Mathf.RoundToInt(x0 * W), 0, W), xb = Mathf.Clamp(Mathf.RoundToInt(x1 * W), 0, W);
                Color32 c32 = c;
                for (int y = ya; y < yb; y++)
                for (int x = xa; x < xb; x++) px[y * W + x] = c32;
            }

            // Layout in normalized coordinates, y up from the bottom of the decal.
            var texts = new List<(string text, float y, float size, Color fill, Color outline)>();
            var white = Color.white;
            switch (kind)
            {
                case Police:
                {
                    var blue = VehiclePalette.Hex("#1f4fd1");
                    var navy = VehiclePalette.Hex("#0b1d4d");
                    Rect(0.20f, 0.64f, blue);
                        Rect(0.155f, 0.18f, blue);
                        Rect(0.655f, 0.68f, navy);
                        texts.Add(("POLICE", 0.42f, 0.36f, white, navy));
                        texts.Add(("RESCUE CITY  -  CALL 112", 0.07f, 0.1f, blue, new Color(1, 1, 1, 0)));
                    break;
                }
                case Fire:
                {
                    var yellow = VehiclePalette.Hex("#ffd400");
                    var dark = VehiclePalette.Hex("#7a0d00");
                    Rect(0.18f, 0.30f, VehiclePalette.Hex("#f6f6f6"));
                    Rect(0.14f, 0.18f, yellow);
                    texts.Add(("FIRE RESCUE", 0.66f, 0.42f, white, dark));
                    texts.Add(("RESCUE CITY  -  CALL 112", 0.24f, 0.09f, VehiclePalette.Hex("#c81e1e"), new Color(1, 1, 1, 0)));
                    break;
                }
                case Ambulance:
                {
                    var green = VehiclePalette.Hex("#18a85c");
                    var yellow = VehiclePalette.Hex("#ffd400");
                    float sq = 0.105f;
                    int cols = Mathf.CeilToInt(1f / (sq * H / W));
                    for (int k = 0; k < cols; k++)
                    {
                        float x0 = k * sq * H / W, x1 = (k + 1) * sq * H / W;
                        Rect(0.30f, 0.30f + sq, k % 2 == 0 ? green : yellow, x0, x1);
                        Rect(0.30f + sq, 0.30f + sq * 2, k % 2 == 0 ? yellow : green, x0, x1);
                    }
                    var dark = VehiclePalette.Hex("#0d4d2b");
                    texts.Add(("AMBULANCE", 0.76f, 0.17f, white, dark));
                    texts.Add(("RESCUE CITY  -  CALL 112", 0.15f, 0.065f, dark, new Color(1, 1, 1, 0)));
                    break;
                }
                default:
                {
                    var teal = VehiclePalette.Hex("#12a3b5");
                    var lime = VehiclePalette.Hex("#8bd13f");
                    Rect(0.0f, 0.16f, teal);
                    Rect(0.16f, 0.22f, lime);
                    texts.Add(("RESCUE CITY BUS", 0.6f, 0.4f, teal, white));
                    break;
                }
            }

            var src = new Texture2D(W, H, TextureFormat.RGBA32, false);
            src.SetPixels32(px);
            src.Apply(false);

            var tex = new Texture2D(W, H, TextureFormat.RGBA32, true)
            {
                name = "Livery_" + kind,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
                hideFlags = HideFlags.DontSave,
            };

            bool drawn = false;
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                RenderTexture rt = null;
                var prev = RenderTexture.active;
                try
                {
                    rt = RenderTexture.GetTemporary(W, H, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    Graphics.Blit(src, rt);
                    RenderTexture.active = rt;
                    var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                    GL.PushMatrix();
                    GL.LoadPixelMatrix(0, W, 0, H);
                    foreach (var t in texts) DrawText(font, t.text, W / 2f, t.y * H, Mathf.RoundToInt(t.size * H), t.fill, t.outline, Mathf.Max(2f, t.size * H * 0.07f));
                    GL.PopMatrix();
                    tex.ReadPixels(new UnityEngine.Rect(0, 0, W, H), 0, 0, false);
                    drawn = true;
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[Vehicles] Livery text rendering failed, using stripes only: {e.Message}");
                }
                finally
                {
                    RenderTexture.active = prev;
                    if (rt) RenderTexture.ReleaseTemporary(rt);
                }
            }
            if (!drawn) tex.SetPixels32(px);
            tex.Apply(true, false);
            UnityEngine.Object.Destroy(src);
            return tex;
        }

        static void DrawText(Font font, string text, float cx, float cy, int size, Color fill, Color outline, float ow)
        {
            const FontStyle style = FontStyle.Bold;
            font.RequestCharactersInTexture(text + "E", size, style);
            float width = 0;
            foreach (char ch in text)
                if (font.GetCharacterInfo(ch, out var ci, size, style)) width += ci.advance;
            font.GetCharacterInfo('E', out var e, size, style);
            float baseY = cy - e.maxY / 2f;
            float startX = cx - width / 2f;
            font.material.SetPass(0);
            GL.Begin(GL.QUADS);
            if (outline.a > 0)
            {
                for (int k = 0; k < 16; k++)
                {
                    float a = k * Mathf.PI * 2 / 16;
                    Glyphs(font, text, startX + Mathf.Cos(a) * ow, baseY + Mathf.Sin(a) * ow, size, style, outline);
                }
            }
            Glyphs(font, text, startX, baseY, size, style, fill);
            GL.End();
        }

        static void Glyphs(Font font, string text, float x, float baseY, int size, FontStyle style, Color color)
        {
            GL.Color(color);
            foreach (char ch in text)
            {
                if (!font.GetCharacterInfo(ch, out var ci, size, style)) continue;
                GL.TexCoord(ci.uvBottomLeft);
                GL.Vertex3(x + ci.minX, baseY + ci.minY, 0);
                GL.TexCoord(ci.uvTopLeft);
                GL.Vertex3(x + ci.minX, baseY + ci.maxY, 0);
                GL.TexCoord(ci.uvTopRight);
                GL.Vertex3(x + ci.maxX, baseY + ci.maxY, 0);
                GL.TexCoord(ci.uvBottomRight);
                GL.Vertex3(x + ci.maxX, baseY + ci.minY, 0);
                x += ci.advance;
            }
        }
    }
}
