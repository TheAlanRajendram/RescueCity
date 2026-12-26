using System;
using UnityEngine;

namespace RescueCity.CityWorld
{
    /// <summary>
    /// Small CPU raster used to paint procedural textures. Coordinates are pixels with the origin at the TOP-left
    /// (like a canvas); rows are flipped when uploading so v = 0 is the bottom. Holds albedo, a height layer
    /// (for normal maps) and a smoothness layer (stored in albedo alpha).
    /// </summary>
    public sealed class TexPainter
    {
        public readonly int W, H;
        public readonly Color[] Albedo;
        public float[] Height;
        public float[] Smooth;

        /// <summary>Global switch for runtime DXT compression of generated textures.</summary>
        public static bool CompressEnabled = true;

        /// <summary>Keep CPU copies of generated textures (needed when saving them as assets in the editor).</summary>
        public static bool KeepReadable;

        public TexPainter(int w, int h, bool height = false, bool smooth = false)
        {
            W = w;
            H = h;
            Albedo = new Color[w * h];
            if (height)
            {
                Height = new float[w * h];
                for (int i = 0; i < Height.Length; i++) Height[i] = 0.5f;
            }
            if (smooth) Smooth = new float[w * h];
        }

        public void Fill(Color c)
        {
            for (int i = 0; i < Albedo.Length; i++) Albedo[i] = c;
        }

        static float Cov(float a0, float a1, int p) => Mathf.Clamp01(Mathf.Min(a1, p + 1) - Mathf.Max(a0, p));

        /// <summary>Anti-aliased, alpha-blended rectangle. Height / smoothness values &lt; 0 leave those layers alone.</summary>
        public void Rect(float x, float y, float w, float h, Color c, float height = -1f, float smooth = -1f, bool wrap = false)
        {
            if (w <= 0 || h <= 0) return;
            int px0 = Mathf.FloorToInt(x), px1 = Mathf.CeilToInt(x + w);
            int py0 = Mathf.FloorToInt(y), py1 = Mathf.CeilToInt(y + h);
            for (int py = py0; py < py1; py++)
            {
                int ry = py;
                if (wrap) ry = ((py % H) + H) % H;
                else if (py < 0 || py >= H) continue;
                float cy = Cov(y, y + h, py);
                for (int px = px0; px < px1; px++)
                {
                    int rx = px;
                    if (wrap) rx = ((px % W) + W) % W;
                    else if (px < 0 || px >= W) continue;
                    float cov = cy * Cov(x, x + w, px);
                    if (cov <= 0) continue;
                    int i = (H - 1 - ry) * W + rx;
                    float a = c.a * cov;
                    var d = Albedo[i];
                    Albedo[i] = new Color(d.r + (c.r - d.r) * a, d.g + (c.g - d.g) * a, d.b + (c.b - d.b) * a, 1f);
                    if (height >= 0 && Height != null) Height[i] += (height - Height[i]) * cov;
                    if (smooth >= 0 && Smooth != null) Smooth[i] += (smooth - Smooth[i]) * cov;
                }
            }
        }

        /// <summary>Vertical gradient rectangle (top colour to bottom colour).</summary>
        public void VGrad(float x, float y, float w, float h, Color top, Color bottom, float height = -1f, float smooth = -1f)
        {
            int rows = Mathf.Max(1, Mathf.CeilToInt(h));
            float step = h / rows;
            for (int r = 0; r < rows; r++)
            {
                float t = rows == 1 ? 0.5f : r / (float)(rows - 1);
                Rect(x, y + r * step, w, step, Color.Lerp(top, bottom, t), height, smooth);
            }
        }

        /// <summary>Filled anti-aliased disc.</summary>
        public void Disc(float cx, float cy, float r, Color c, float height = -1f, float smooth = -1f, bool wrap = false)
        {
            int x0 = Mathf.FloorToInt(cx - r - 1), x1 = Mathf.CeilToInt(cx + r + 1);
            int y0 = Mathf.FloorToInt(cy - r - 1), y1 = Mathf.CeilToInt(cy + r + 1);
            for (int py = y0; py < y1; py++)
            {
                int ry = wrap ? ((py % H) + H) % H : py;
                if (ry < 0 || ry >= H) continue;
                for (int px = x0; px < x1; px++)
                {
                    int rx = wrap ? ((px % W) + W) % W : px;
                    if (rx < 0 || rx >= W) continue;
                    float d = Mathf.Sqrt((px + 0.5f - cx) * (px + 0.5f - cx) + (py + 0.5f - cy) * (py + 0.5f - cy));
                    float cov = Mathf.Clamp01(r - d + 0.5f);
                    if (cov <= 0) continue;
                    int i = (H - 1 - ry) * W + rx;
                    float a = c.a * cov;
                    var dc = Albedo[i];
                    Albedo[i] = new Color(dc.r + (c.r - dc.r) * a, dc.g + (c.g - dc.g) * a, dc.b + (c.b - dc.b) * a, 1f);
                    if (height >= 0 && Height != null) Height[i] += (height - Height[i]) * cov;
                    if (smooth >= 0 && Smooth != null) Smooth[i] += (smooth - Smooth[i]) * cov;
                }
            }
        }

        /// <summary>Thick anti-aliased line segment.</summary>
        public void Line(float x0, float y0, float x1, float y1, float width, Color c, float height = -1f, bool wrap = false)
        {
            float len = Mathf.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
            int steps = Mathf.Max(1, Mathf.CeilToInt(len / Mathf.Max(0.5f, width * 0.35f)));
            for (int s = 0; s <= steps; s++)
            {
                float t = s / (float)steps;
                Disc(Mathf.Lerp(x0, x1, t), Mathf.Lerp(y0, y1, t), width * 0.5f, new Color(c.r, c.g, c.b, c.a * 0.5f), height, -1f, wrap);
            }
        }

        /// <summary>Multiplies every pixel by (1 + amount * noise) using tileable value noise with the given cell size.</summary>
        public void ValueNoise(float cell, float amount, int seed, float heightAmount = 0f)
        {
            int cw = Mathf.Max(1, Mathf.RoundToInt(W / cell)), ch = Mathf.Max(1, Mathf.RoundToInt(H / cell));
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    float n = Noise.Tileable(x * cw / (float)W, y * ch / (float)H, cw, ch, seed) * 2f - 1f;
                    int i = y * W + x;
                    float k = 1f + n * amount;
                    var c = Albedo[i];
                    Albedo[i] = new Color(c.r * k, c.g * k, c.b * k, 1f);
                    if (heightAmount != 0 && Height != null) Height[i] += n * heightAmount;
                }
            }
        }

        /// <summary>Per-pixel speckle noise (white-ish or dark specks).</summary>
        public void Speckle(float amount, int seed, float heightAmount = 0f)
        {
            uint s = (uint)seed * 2654435761u + 1u;
            for (int i = 0; i < Albedo.Length; i++)
            {
                s ^= s << 13; s ^= s >> 17; s ^= s << 5;
                float n = (s & 0xffff) / 65535f * 2f - 1f;
                float k = 1f + n * amount;
                var c = Albedo[i];
                Albedo[i] = new Color(c.r * k, c.g * k, c.b * k, 1f);
                if (heightAmount != 0 && Height != null) Height[i] += n * heightAmount;
            }
        }

        /// <summary>Packs albedo (+ smoothness in alpha) into upload-ready pixels. Thread-safe (no Unity API).</summary>
        public TexData Bake(string name, bool mipmaps = true, bool linear = false, TextureWrapMode wrap = TextureWrapMode.Repeat, int aniso = 4, bool compress = true)
        {
            var px = new Color32[W * H];
            for (int i = 0; i < px.Length; i++)
            {
                var c = Albedo[i];
                float a = Smooth != null ? Smooth[i] : 1f;
                px[i] = new Color32(B(c.r), B(c.g), B(c.b), B(a));
            }
            return new TexData { name = name, w = W, h = H, px = px, mipmaps = mipmaps, linear = linear, wrap = wrap, aniso = aniso, compress = compress };
        }

        static byte B(float v) => (byte)(v <= 0f ? 0 : v >= 1f ? 255 : (int)(v * 255f + 0.5f));

        /// <summary>Tangent-space normal map (RGB, alpha = 1) from the height layer. Thread-safe.</summary>
        public TexData BakeNormal(string name, float strength, bool compress = true)
        {
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
            {
                int yu = (y + 1) % H, yd = (y - 1 + H) % H;
                for (int x = 0; x < W; x++)
                {
                    int xr = (x + 1) % W, xl = (x - 1 + W) % W;
                    float dx = (Height[y * W + xr] - Height[y * W + xl]) * strength;
                    float dy = (Height[yu * W + x] - Height[yd * W + x]) * strength;
                    float inv = 1f / (float)Math.Sqrt(dx * dx + dy * dy + 1f);
                    px[y * W + x] = new Color32(B(-dx * inv * 0.5f + 0.5f), B(-dy * inv * 0.5f + 0.5f), B(inv * 0.5f + 0.5f), 255);
                }
            }
            return new TexData { name = name, w = W, h = H, px = px, mipmaps = true, linear = true, wrap = TextureWrapMode.Repeat, aniso = 4, compress = compress };
        }

        public Texture2D ToTexture(string name, bool mipmaps = true, bool linear = false, TextureWrapMode wrap = TextureWrapMode.Repeat, int aniso = 4, bool compress = true) =>
            Bake(name, mipmaps, linear, wrap, aniso, compress).Upload();
    }

    /// <summary>Painted pixels waiting to be uploaded to the GPU (main thread).</summary>
    public sealed class TexData
    {
        public string name;
        public int w, h, aniso;
        public Color32[] px;
        public bool mipmaps, linear, compress;
        public TextureWrapMode wrap;

        public Texture2D Upload()
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, mipmaps, linear) { name = name, wrapMode = wrap, anisoLevel = aniso, filterMode = FilterMode.Trilinear };
            tex.SetPixels32(px);
            tex.Apply(mipmaps, false);
            if (compress && TexPainter.CompressEnabled && SystemInfo.SupportsTextureFormat(TextureFormat.DXT5) && w % 4 == 0 && h % 4 == 0)
                tex.Compress(false);
            tex.Apply(false, !TexPainter.KeepReadable);
            px = null;
            return tex;
        }
    }
    /// <summary>Deterministic hash-based tileable value noise.</summary>
    public static class Noise
    {
        public static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)seed * 2246822519u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xffffff) / 16777215f;
            }
        }

        /// <summary>Value noise in [0,1] that tiles with period (pw, ph) cells.</summary>
        public static float Tileable(float x, float y, int pw, int ph, int seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3 - 2 * fx);
            fy = fy * fy * (3 - 2 * fy);
            int x0 = ((xi % pw) + pw) % pw, x1 = (x0 + 1) % pw;
            int y0 = ((yi % ph) + ph) % ph, y1 = (y0 + 1) % ph;
            float a = Hash(x0, y0, seed), b = Hash(x1, y0, seed), c = Hash(x0, y1, seed), d = Hash(x1, y1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        /// <summary>Two-octave tileable fractal noise in about [0,1].</summary>
        public static float Fractal(float u, float v, int baseCells, int seed)
        {
            float n = Tileable(u * baseCells, v * baseCells, baseCells, baseCells, seed) * 0.6f;
            n += Tileable(u * baseCells * 2, v * baseCells * 2, baseCells * 2, baseCells * 2, seed + 17) * 0.28f;
            n += Tileable(u * baseCells * 4, v * baseCells * 4, baseCells * 4, baseCells * 4, seed + 31) * 0.12f;
            return n;
        }
    }
}
