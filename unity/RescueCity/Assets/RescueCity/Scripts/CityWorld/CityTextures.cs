using System;
using System.Collections.Generic;
using RescueCity.Core;
using UnityEngine;

namespace RescueCity.CityWorld
{
    public enum FacadeKind { Tower, Office, Shop, House, Warehouse, Station }

    /// <summary>Albedo (smoothness in alpha), normal and night-window emission for one facade style.</summary>
    public sealed class FacadeSet
    {
        public Texture2D albedo, normal, night;
        /// <summary>Meters covered by one facade tile; textures hold <see cref="CityTextures.FacadeTiles"/> x that.</summary>
        public float tileW, tileH;
    }

    /// <summary>Painted (not yet uploaded) facade textures.</summary>
    public sealed class FacadeData
    {
        public TexData albedo, normal, night;
        /// <summary>Meters covered by one facade tile; textures hold <see cref="CityTextures.FacadeTiles"/> x that.</summary>
        public float tileW, tileH;
    }

    /// <summary>Procedurally painted, deterministic city textures (no texture assets required).</summary>
    public static class CityTextures
    {
        /// <summary>Each facade texture holds this many tiles per side so night windows don't repeat every tile.</summary>
        public const int FacadeTiles = 2;
        const int FacadePx = 1024;
        const int NightPx = 512;

        public static Vector2 FacadeTile(FacadeKind k)
        {
            switch (k)
            {
                case FacadeKind.Shop: return new Vector2(8f, 6.4f);
                case FacadeKind.House: return new Vector2(7f, 6f);
                case FacadeKind.Warehouse: return new Vector2(12f, 12f);
                default: return new Vector2(8f, 7f);
            }
        }

        /// <summary>Parses "#rrggbb" (thread-safe, unlike ColorUtility).</summary>
        public static Color Hex(string hex)
        {
            int s = hex.Length > 0 && hex[0] == '#' ? 1 : 0;
            int v = Convert.ToInt32(hex.Substring(s, 6), 16);
            return new Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f, 1f);
        }

        static Color A(Color c, float a) => new Color(c.r, c.g, c.b, a);

        // ------------------------------------------------------------------ facades

        sealed class FacadePainter
        {
            public readonly TexPainter P;
            public readonly float Sx, Sy, Tw, Th;
            public float Ox, Oy;
            public readonly List<(Rect r, int floor, int tile)> Windows = new List<(Rect, int, int)>();
            public int Tile;

            public FacadePainter(TexPainter p, float tw, float th)
            {
                P = p;
                Tw = tw;
                Th = th;
                Sx = p.W / (tw * FacadeTiles);
                Sy = p.H / (th * FacadeTiles);
            }

            public void Rect(float x, float y, float w, float h, Color c, float height = -1, float smooth = -1) =>
                P.Rect((Ox + x) * Sx, (Oy + y) * Sy, w * Sx, h * Sy, c, height, smooth);

            public void VGrad(float x, float y, float w, float h, Color top, Color bottom, float height = -1, float smooth = -1) =>
                P.VGrad((Ox + x) * Sx, (Oy + y) * Sy, w * Sx, h * Sy, top, bottom, height, smooth);

            public void Window(float x, float y, float w, float h, int floor, Color frame, Color g0, Color g1, Color g2,
                int mullions = 0, float transom = -1, Color? sill = null, Color? lintel = null, float recess = 0.07f)
            {
                if (recess > 0) Rect(x - recess, y - recess, w + recess * 2, h + recess * 2, new Color(0, 0, 0, 0.22f), 0.35f);
                if (lintel.HasValue) Rect(x - 0.12f, y - 0.26f, w + 0.24f, 0.22f, lintel.Value, 0.85f, 0.1f);
                Rect(x, y, w, h, frame, 0.5f, 0.35f);
                const float f = 0.07f;
                VGrad(x + f, y + f, w - f * 2, (h - f * 2) * 0.55f, g0, g1, 0.18f, 0.92f);
                VGrad(x + f, y + f + (h - f * 2) * 0.55f, w - f * 2, (h - f * 2) * 0.45f, g1, g2, 0.18f, 0.92f);
                // Shadow under the lintel and a soft sky glint.
                VGrad(x + f, y + f, w - f * 2, (h - f * 2) * 0.2f, new Color(0, 0, 0, 0.35f), new Color(0, 0, 0, 0f));
                Rect(x + f + (w - f * 2) * 0.18f, y + f, (w - f * 2) * 0.16f, h - f * 2, new Color(1, 1, 1, 0.07f));
                for (int k = 1; k <= mullions; k++)
                {
                    float mx = x + w * k / (mullions + 1);
                    Rect(mx - 0.035f, y, 0.07f, h, frame, 0.5f, 0.35f);
                }
                if (transom >= 0) Rect(x, y + transom, w, 0.06f, frame, 0.5f, 0.35f);
                if (sill.HasValue)
                {
                    Rect(x - 0.12f, y + h, w + 0.24f, 0.1f, sill.Value, 0.9f, 0.1f);
                    Rect(x - 0.1f, y + h + 0.1f, w + 0.2f, 0.1f, new Color(0, 0, 0, 0.18f), 0.45f);
                }
                Windows.Add((new Rect(Ox + x + f, Oy + y + f, w - f * 2, h - f * 2), floor, Tile));
            }
        }

        static void PaintFacadeTile(FacadeKind kind, FacadePainter p, Rng rng)
        {
            float tw = p.Tw, th = p.Th;
            switch (kind)
            {
                case FacadeKind.Tower:
                {
                    p.Rect(0, 0, tw, th, Hex("#e4e9ee"), 0.6f, 0.3f);
                    for (int f = 0; f < 2; f++)
                    {
                        float fy = f * 3.5f;
                        p.VGrad(0, fy, tw, 0.95f, Hex("#e9eef2"), Hex("#cfd7df"), 0.6f, 0.3f);
                        p.Rect(0, fy + 0.95f, tw, 0.05f, new Color(0, 0, 0, 0.35f), 0.4f);
                        for (int k = 0; k < 4; k++)
                        {
                            float x = k * 2f + 0.08f;
                            p.Window(x, fy + 1.0f, 1.84f, 2.5f, f, Hex("#aeb9c4"), Hex("#86a9c6"), Hex("#3a5d7e"), Hex("#1e3550"), recess: 0);
                            p.Rect(x + 0.1f, fy + 1.2f, 1.64f, 0.04f, new Color(0.8f, 0.86f, 0.94f, 0.12f));
                        }
                    }
                    for (int k = 0; k <= 4; k++) p.Rect(k * 2f - 0.08f, 0, 0.16f, th, Hex("#c2ccd5"), 0.95f, 0.45f);
                    break;
                }
                case FacadeKind.Office:
                case FacadeKind.Station:
                {
                    bool station = kind == FacadeKind.Station;
                    p.Rect(0, 0, tw, th, station ? Hex("#f2f4f6") : Hex("#ece6dc"), 0.6f, 0.08f);
                    for (float y = 0.7f; y < th; y += station ? 3.5f : 0.7f) p.Rect(0, y, tw, 0.03f, new Color(0, 0, 0, 0.07f), 0.5f);
                    if (station) for (float x = 0; x < tw; x += tw / 3f) p.Rect(x, 0, 0.03f, th, new Color(0, 0, 0, 0.07f), 0.5f);
                    for (int f = 0; f < 2; f++)
                    {
                        float fy = f * 3.5f;
                        p.Rect(0, fy, tw, 0.22f, station ? Color.white : Hex("#f7f3ec"), 0.88f, 0.1f);
                        p.Rect(0, fy + 0.22f, tw, 0.08f, new Color(0, 0, 0, 0.16f), 0.45f);
                        float cw = tw / 3f;
                        for (int k = 0; k < 3; k++)
                        {
                            if (station)
                                p.Window(k * cw + 0.33f, fy + 0.75f, 2.0f, 2.25f, f, Hex("#3d5a80"), Hex("#7fa0bd"), Hex("#36546f"), Hex("#203448"), 1, -1, Color.white);
                            else
                                p.Window(k * cw + 0.48f, fy + 0.85f, 1.7f, 2.05f, f, Hex("#5a636d"), Hex("#7f9db8"), Hex("#34506a"), Hex("#1f3044"), 1, 0.55f, Hex("#f4f1ea"), Hex("#f1ece4"));
                        }
                    }
                    break;
                }
                case FacadeKind.Shop:
                {
                    p.Rect(0, 0, tw, th, Hex("#efe9e2"), 0.4f, 0.05f);
                    const float bh = 0.085f, bw = 0.28f;
                    int row = 0;
                    for (float y = 0; y < th; y += bh + 0.015f, row++)
                    {
                        for (float x = row % 2 == 1 ? -bw / 2 : 0; x < tw; x += bw + 0.03f)
                        {
                            float v = rng.Range(0.84f, 0.965f);
                            var c = new Color(v, v - rng.Range(0.015f, 0.05f), v - rng.Range(0.04f, 0.09f));
                            p.Rect(Mathf.Max(0, x), y, Mathf.Min(bw, tw - Mathf.Max(0, x)), bh, c, 0.62f);
                        }
                    }
                    for (int f = 0; f < 2; f++)
                    {
                        float fy = f * 3.2f;
                        p.Rect(0, fy + 3.05f, tw, 0.15f, Hex("#f3eee6"), 0.85f, 0.08f);
                        for (int k = 0; k < 2; k++)
                            p.Window(k * 4f + 1.2f, fy + 0.8f, 1.6f, 1.85f, f, Hex("#f5f3ee"), Hex("#8fb0c9"), Hex("#3e5b76"), Hex("#22364a"), 1, 0.45f, Hex("#efe8dc"), Hex("#efe8dc"));
                    }
                    break;
                }
                case FacadeKind.House:
                {
                    p.Rect(0, 0, tw, th, Hex("#f6f2ec"), 0.5f, 0.06f);
                    for (float y = 0; y < th; y += 0.2f)
                    {
                        p.VGrad(0, y, tw, 0.04f, new Color(0, 0, 0, 0.16f), new Color(0, 0, 0, 0.02f), 0.3f);
                        p.Rect(0, y + 0.04f, tw, 0.16f, new Color(1, 1, 1, 0.04f), 0.65f);
                    }
                    for (int f = 0; f < 2; f++)
                    {
                        float fy = f * 3f;
                        for (int k = 0; k < 2; k++)
                        {
                            float x = k * 3.5f + 1.15f, y = fy + 0.8f;
                            foreach (var sx in new[] { x - 0.55f, x + 1.33f })
                            {
                                p.Rect(sx, y, 0.42f, 1.4f, Hex("#7d8796"), 0.7f, 0.1f);
                                for (float s = y + 0.1f; s < y + 1.35f; s += 0.12f) p.Rect(sx + 0.05f, s, 0.32f, 0.04f, new Color(0, 0, 0, 0.18f), 0.55f);
                            }
                            p.Window(x, y, 1.2f, 1.4f, f, Color.white, Hex("#93b4cc"), Hex("#46637d"), Hex("#283c50"), 1, 0.66f, Color.white, null, 0.05f);
                        }
                    }
                    break;
                }
                case FacadeKind.Warehouse:
                {
                    p.Rect(0, 0, tw, th, Hex("#dcdcd6"), 0.5f, 0.2f);
                    const float period = 0.3f;
                    for (float x = 0; x < tw; x += period / 6f)
                    {
                        float t = Mathf.Sin(x / period * Mathf.PI * 2f);
                        p.Rect(x, 0, period / 6f, th, t > 0 ? new Color(1, 1, 1, t * 0.12f) : new Color(0, 0, 0, -t * 0.14f), 0.5f + t * 0.35f);
                    }
                    p.VGrad(0, th - 2.2f, tw, 2.2f, new Color(0.24f, 0.22f, 0.2f, 0f), new Color(0.24f, 0.22f, 0.2f, 0.25f));
                    for (float x = 0; x < tw - 0.5f; x += 1.5f)
                        p.Window(x + 0.1f, 1.1f, 1.3f, 0.8f, 0, Hex("#6f777f"), Hex("#9dbdd2"), Hex("#567890"), Hex("#344d63"), recess: 0.04f);
                    // Roller door + personnel door.
                    p.Rect(3.0f, th - 5.2f, 6.0f, 5.2f, Hex("#58626c"), 0.75f, 0.2f);
                    for (float y = th - 4.95f; y < th; y += 0.16f)
                    {
                        p.VGrad(3.25f, y, 5.5f, 0.16f, Hex("#d4d8dc"), Hex("#a9b0b8"), 0.6f, 0.25f);
                        p.Rect(3.25f, y + 0.14f, 5.5f, 0.02f, new Color(0, 0, 0, 0.25f), 0.3f);
                    }
                    for (float y = th - 5.2f; y < th - 0.01f; y += 0.5f)
                    {
                        p.Rect(2.75f, y, 0.25f, 0.25f, Hex("#f2c230"), 0.8f);
                        p.Rect(2.75f, y + 0.25f, 0.25f, 0.25f, Hex("#2b2b2b"), 0.8f);
                    }
                    p.Rect(10.2f, th - 2.3f, 1.1f, 2.3f, Hex("#5f6c79"), 0.7f, 0.2f);
                    p.Rect(10.95f, th - 1.25f, 0.12f, 0.05f, Hex("#dddddd"), 0.9f, 0.5f);
                    break;
                }
            }
        }

        static readonly string[] NightColors = { "#ffd387", "#ffd387", "#ffc970", "#fff0d2", "#fff0d2", "#cfe6ff", "#ffe2b0" };

        public static FacadeData Facade(FacadeKind kind)
        {
            var tile = FacadeTile(kind);
            var rng = new Rng(977 * ((int)kind + 3) + 11);
            var tp = new TexPainter(FacadePx, FacadePx, true, true);
            var fp = new FacadePainter(tp, tile.x, tile.y);
            for (int ty = 0; ty < FacadeTiles; ty++)
            for (int tx = 0; tx < FacadeTiles; tx++)
            {
                fp.Ox = tx * tile.x;
                fp.Oy = ty * tile.y;
                fp.Tile = ty * FacadeTiles + tx;
                PaintFacadeTile(kind, fp, new Rng(977 * ((int)kind + 3) + 11));
            }
            fp.Ox = fp.Oy = 0;
            tp.Speckle(0.035f, 5 + (int)kind, 0.01f);
            // Soft grime streaks for a lived-in look.
            for (int i = 0; i < 14; i++)
            {
                float x = rng.Range(0, FacadePx), w = rng.Range(8, 50);
                tp.VGrad(x, 0, w, FacadePx, new Color(0.24f, 0.21f, 0.18f, 0.05f), new Color(0.24f, 0.21f, 0.18f, 0f));
            }

            var set = new FacadeData { tileW = tile.x, tileH = tile.y };
            set.albedo = tp.Bake($"facade-{kind}");
            set.normal = tp.BakeNormal($"facade-{kind}-normal", kind == FacadeKind.Warehouse ? 6f : 10f);

            var night = new TexPainter(NightPx, NightPx);
            night.Fill(Color.black);
            var nrng = new Rng(131 * ((int)kind + 1) + 7);
            float lit = kind == FacadeKind.Tower ? 0.5f : kind == FacadeKind.Warehouse ? 0.3f : kind == FacadeKind.House ? 0.5f : 0.45f;
            float nsx = NightPx / (tile.x * FacadeTiles), nsy = NightPx / (tile.y * FacadeTiles);
            var floorLit = new Dictionary<(int, int), (bool, Color)>();
            foreach (var (r, floor, t) in fp.Windows)
            {
                if (!floorLit.ContainsKey((t, floor)))
                    floorLit[(t, floor)] = (nrng.Next() < lit, Hex(nrng.Pick(NightColors)));
                bool on;
                Color col;
                if (kind == FacadeKind.Tower)
                {
                    var fl = floorLit[(t, floor)];
                    on = fl.Item1 && nrng.Chance(0.85);
                    col = fl.Item2;
                }
                else
                {
                    on = nrng.Chance(lit);
                    col = Hex(nrng.Pick(NightColors));
                }
                if (!on) continue;
                float bright = nrng.Range(0.55f, 1f);
                night.VGrad(r.x * nsx, r.y * nsy, r.width * nsx, r.height * nsy, col * bright, new Color(0.47f, 0.31f, 0.16f) * bright);
                if (kind != FacadeKind.Tower && kind != FacadeKind.Warehouse && nrng.Chance(0.35))
                {
                    night.Rect(r.x * nsx, r.y * nsy, r.width * 0.22f * nsx, r.height * nsy, new Color(0, 0, 0, 0.45f));
                    night.Rect((r.x + r.width * 0.78f) * nsx, r.y * nsy, r.width * 0.22f * nsx, r.height * nsy, new Color(0, 0, 0, 0.45f));
                }
            }
            set.night = night.Bake($"facade-{kind}-night");
            return set;
        }

        // ------------------------------------------------------------------ storefronts

        /// <summary>Rows in the storefront atlas: 0-2 shops, 3 office/tower lobby, 4 station ground floor.</summary>
        public const int StorefrontRows = 5;
        public const float StorefrontModule = 6f;
        public const float StorefrontH = 4.4f;

        public static (TexData albedo, TexData night) Storefronts()
        {
            const int w = 512, rowPx = 256;
            var tp = new TexPainter(w, rowPx * StorefrontRows, false, true);
            var night = new TexPainter(w / 2, rowPx * StorefrontRows / 2);
            night.Fill(Color.black);
            float sx = w / StorefrontModule, sy = rowPx / StorefrontH;
            float nsx = (w / 2f) / StorefrontModule, nsy = (rowPx / 2f) / StorefrontH;
            var rng = new Rng(4242);
            string[] fascia = { "#2f5d50", "#7a2f3b", "#2d4a7a" };
            for (int row = 0; row < StorefrontRows; row++)
            {
                float oy = row * rowPx;
                void R(float x, float y, float ww, float hh, Color c, float smooth = -1) => tp.Rect(x * sx, oy + y * sy, ww * sx, hh * sy, c, -1, smooth);
                void G(float x, float y, float ww, float hh, Color a, Color b, float smooth = -1) => tp.VGrad(x * sx, oy + y * sy, ww * sx, hh * sy, a, b, -1, smooth);
                void N(float x, float y, float ww, float hh, Color a, Color b) => night.VGrad(x * nsx, row * rowPx / 2f + y * nsy, ww * nsx, hh * nsy, a, b);
                bool lobby = row == 3, station = row == 4;
                R(0, 0, StorefrontModule, StorefrontH, lobby ? Hex("#cfd3d6") : station ? Hex("#e9edf0") : Hex("#e8e1d6"), 0.15f);
                if (!lobby && !station)
                {
                    // Fascia band for the shop sign.
                    R(0, 0, StorefrontModule, 0.95f, Hex(fascia[row]), 0.3f);
                    R(0, 0.95f, StorefrontModule, 0.08f, new Color(0, 0, 0, 0.3f));
                    // Display window with a cosy interior.
                    float wx = 0.35f, wy = 1.25f, ww = 3.6f, wh = 2.65f;
                    R(wx - 0.08f, wy - 0.08f, ww + 0.16f, wh + 0.16f, Hex("#3b3f45"), 0.4f);
                    G(wx, wy, ww, wh, Hex("#e8d9b8"), Hex("#8b6f4e"), 0.85f);
                    for (int s = 0; s < 3; s++) R(wx + 0.1f, wy + 0.7f + s * 0.65f, ww - 0.2f, 0.06f, Hex("#5e4a35"), 0.4f);
                    for (int g = 0; g < 9; g++)
                    {
                        var c = Color.HSVToRGB(rng.Range(0f, 1f), 0.55f, 0.85f);
                        R(wx + 0.2f + rng.Range(0f, ww - 0.6f), wy + 0.35f + (g % 3) * 0.65f, rng.Range(0.18f, 0.4f), 0.32f, c, 0.4f);
                    }
                    R(wx, wy, ww, 0.25f, new Color(0, 0, 0, 0.25f));
                    R(wx + ww * 0.15f, wy, ww * 0.1f, wh, new Color(1, 1, 1, 0.1f));
                    N(wx, wy, ww, wh, Hex("#ffe2a8"), Hex("#c98a45"));
                    // Glass door.
                    float dx = 4.4f, dw = 1.25f;
                    R(dx - 0.08f, 1.25f, dw + 0.16f, StorefrontH - 1.25f, Hex("#3b3f45"), 0.4f);
                    G(dx, 1.33f, dw, StorefrontH - 1.33f, Hex("#9cb7c9"), Hex("#33495c"), 0.9f);
                    R(dx + dw - 0.25f, 2.7f, 0.06f, 0.5f, Hex("#d8d8d8"), 0.8f);
                    N(dx, 1.33f, dw, StorefrontH - 1.33f, Hex("#ffd892"), Hex("#a0703c"));
                    R(0, StorefrontH - 0.25f, StorefrontModule, 0.25f, Hex("#8c8478"), 0.1f);
                }
                else
                {
                    // Lobby: granite band, tall glazing, revolving-door hint.
                    R(0, 0, StorefrontModule, 0.6f, lobby ? Hex("#6d7378") : Hex("#d9dee2"), 0.6f);
                    R(0, 0.6f, StorefrontModule, 0.06f, new Color(0, 0, 0, 0.3f));
                    for (int k = 0; k < 3; k++)
                    {
                        float x = 0.12f + k * 2f;
                        R(x, 0.75f, 1.76f, StorefrontH - 0.75f, Hex("#5f666d"), 0.5f);
                        G(x + 0.06f, 0.81f, 1.64f, StorefrontH - 0.81f, Hex("#a9c2d6"), Hex("#2d4357"), 0.92f);
                        N(x + 0.06f, 0.81f, 1.64f, StorefrontH - 0.81f, Hex("#fff1d6"), Hex("#b99a6a"));
                    }
                    R(2.12f, 2.0f, 1.76f, 0.06f, Hex("#5f666d"), 0.5f);
                    R(2.9f, 2.06f, 0.2f, StorefrontH - 2.06f, Hex("#5f666d"), 0.5f);
                    R(0, StorefrontH - 0.2f, StorefrontModule, 0.2f, Hex("#4b5157"), 0.3f);
                }
            }
            tp.Speckle(0.025f, 99);
            return (tp.Bake("storefronts", aniso: 4), night.Bake("storefronts-night"));
        }

        // ------------------------------------------------------------------ ground & materials

        public static TexData Asphalt(out TexData normal)
        {
            const int S = 512;
            var p = new TexPainter(S, S, true, true);
            p.Fill(Hex("#5a5d62"));
            for (int i = 0; i < p.Smooth.Length; i++) p.Smooth[i] = 0.22f;
            ApplyFractal(p, 6, 0.10f, 11);
            p.Speckle(0.12f, 12, 0.25f);
            var rng = new Rng(13);
            for (int i = 0; i < 10; i++)
                p.Disc(rng.Range(0, S), rng.Range(0, S), rng.Range(10, 40), new Color(0.2f, 0.2f, 0.21f, 0.12f), -1, 0.3f, true);
            for (int i = 0; i < 6; i++)
            {
                float x = rng.Range(0, S), y = rng.Range(0, S);
                for (int s = 0; s < 6; s++)
                {
                    float nx = x + rng.Range(-30, 30), ny = y + rng.Range(-30, 30);
                    p.Line(x, y, nx, ny, 1.6f, new Color(0.15f, 0.15f, 0.16f, 0.55f), 0.2f, true);
                    x = nx;
                    y = ny;
                }
            }
            normal = p.BakeNormal("asphalt-normal", 2.5f);
            return p.Bake("asphalt", aniso: 8);
        }

        /// <summary>Sidewalk slabs, 1 texture = 4 m.</summary>
        public static TexData Pavers(out TexData normal)
        {
            const int S = 512;
            const float slab = S / 4f;
            var p = new TexPainter(S, S, true, true);
            p.Fill(Hex("#c9c5bd"));
            var rng = new Rng(21);
            for (int y = 0; y < 4; y++)
            for (int x = 0; x < 4; x++)
            {
                float v = rng.Range(0.93f, 1.05f);
                p.Rect(x * slab, y * slab, slab, slab, new Color(0.79f * v, 0.77f * v, 0.74f * v), 0.55f + rng.Range(-0.03f, 0.03f), 0.12f);
            }
            for (int k = 0; k <= 4; k++)
            {
                p.Rect(k * slab - 1.5f, 0, 3f, S, new Color(0.35f, 0.34f, 0.32f, 0.8f), 0.2f, 0.05f, true);
                p.Rect(0, k * slab - 1.5f, S, 3f, new Color(0.35f, 0.34f, 0.32f, 0.8f), 0.2f, 0.05f, true);
            }
            p.Speckle(0.06f, 22, 0.05f);
            ApplyFractal(p, 4, 0.04f, 23);
            normal = p.BakeNormal("pavers-normal", 4f);
            return p.Bake("pavers", aniso: 8);
        }

        /// <summary>Two-tone plaza bricks in running bond, 1 texture = 6 m.</summary>
        public static TexData Plaza(out TexData normal)
        {
            const int S = 512;
            var p = new TexPainter(S, S, true, true);
            p.Fill(Hex("#8f8a82"));
            var rng = new Rng(31);
            float bw = S / 10f, bh = S / 20f;
            for (int r = 0; r < 20; r++)
            for (int c = -1; c < 10; c++)
            {
                float x = c * bw + (r % 2 == 1 ? bw / 2 : 0);
                bool warm = rng.Chance(0.35);
                float v = rng.Range(0.9f, 1.06f);
                var col = warm ? new Color(0.80f * v, 0.70f * v, 0.60f * v) : new Color(0.78f * v, 0.77f * v, 0.75f * v);
                p.Rect(x + 1.5f, r * bh + 1.5f, bw - 3f, bh - 3f, col, 0.6f, 0.12f, true);
            }
            p.Speckle(0.05f, 32, 0.04f);
            normal = p.BakeNormal("plaza-normal", 4f);
            return p.Bake("plaza", aniso: 8);
        }

        public static TexData Grass()
        {
            const int S = 512;
            var p = new TexPainter(S, S, false, true);
            p.Fill(Hex("#5f9440"));
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float n = Noise.Fractal(x / (float)S, y / (float)S, 4, 41);
                float m = Noise.Fractal(x / (float)S, y / (float)S, 16, 42);
                int i = y * S + x;
                var c = Color.Lerp(Hex("#4f8434"), Hex("#7aa84a"), n);
                c = Color.Lerp(c, Hex("#6d9a3c"), m * 0.3f);
                p.Albedo[i] = c;
                p.Smooth[i] = 0.08f;
            }
            p.Speckle(0.14f, 43);
            var rng = new Rng(44);
            for (int i = 0; i < 900; i++)
            {
                float x = rng.Range(0, S), y = rng.Range(0, S);
                p.Rect(x, y, 1f, rng.Range(2f, 5f), new Color(0.35f, 0.55f, 0.2f, 0.35f), -1, -1, true);
            }
            for (int i = 0; i < 40; i++)
                p.Disc(rng.Range(0, S), rng.Range(0, S), 1.3f, rng.Chance(0.5) ? new Color(1f, 0.96f, 0.6f, 0.8f) : new Color(1f, 1f, 1f, 0.8f), -1, -1, true);
            return p.Bake("grass", aniso: 8);
        }

        /// <summary>Large-scale ground variation (lighter/darker patches) multiplied into big grass planes.</summary>
        public static TexData GrassMacro()
        {
            const int S = 256;
            var p = new TexPainter(S, S, false, true);
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float n = Noise.Fractal(x / (float)S, y / (float)S, 3, 51);
                int i = y * S + x;
                p.Albedo[i] = Color.Lerp(Hex("#4d7f33"), Hex("#86ad4f"), n);
                p.Smooth[i] = 0.08f;
            }
            p.Speckle(0.05f, 52);
            return p.Bake("grass-macro", aniso: 4);
        }

        public static TexData Concrete(out TexData normal)
        {
            const int S = 512;
            var p = new TexPainter(S, S, true, true);
            p.Fill(Hex("#b2b0aa"));
            for (int i = 0; i < p.Smooth.Length; i++) p.Smooth[i] = 0.15f;
            ApplyFractal(p, 5, 0.07f, 61);
            p.Speckle(0.06f, 62, 0.08f);
            p.Rect(0, S / 2f - 1, S, 2, new Color(0.3f, 0.3f, 0.3f, 0.6f), 0.25f, -1, true);
            p.Rect(S / 2f - 1, 0, 2, S, new Color(0.3f, 0.3f, 0.3f, 0.6f), 0.25f, -1, true);
            p.Rect(0, -1, S, 2, new Color(0.3f, 0.3f, 0.3f, 0.6f), 0.25f, -1, true);
            p.Rect(-1, 0, 2, S, new Color(0.3f, 0.3f, 0.3f, 0.6f), 0.25f, -1, true);
            var rng = new Rng(63);
            for (int i = 0; i < 8; i++) p.Disc(rng.Range(0, S), rng.Range(0, S), rng.Range(12, 36), new Color(0.35f, 0.33f, 0.3f, 0.08f), -1, -1, true);
            normal = p.BakeNormal("concrete-normal", 3f);
            return p.Bake("concrete", aniso: 8);
        }

        public static TexData Gravel()
        {
            const int S = 256;
            var p = new TexPainter(S, S, false, true);
            p.Fill(Hex("#d3c29c"));
            p.Speckle(0.12f, 71);
            var rng = new Rng(72);
            for (int i = 0; i < 700; i++)
            {
                float v = rng.Range(0.7f, 1.1f);
                p.Disc(rng.Range(0, S), rng.Range(0, S), rng.Range(0.6f, 1.6f), new Color(0.8f * v, 0.74f * v, 0.6f * v, 0.8f), -1, -1, true);
            }
            return p.Bake("gravel", aniso: 8);
        }

        public static TexData Sand()
        {
            const int S = 256;
            var p = new TexPainter(S, S, false, true);
            p.Fill(Hex("#e8d6a6"));
            ApplyFractal(p, 4, 0.05f, 81);
            p.Speckle(0.1f, 82);
            return p.Bake("sand", aniso: 4);
        }

        /// <summary>Pitched-roof tiles (neutral, tinted by material). 1 texture = 3 m.</summary>
        public static TexData RoofTiles(out TexData normal)
        {
            const int S = 256;
            var p = new TexPainter(S, S, true, true);
            p.Fill(Hex("#d9d9d9"));
            int rows = 10;
            float rh = S / (float)rows;
            var rng = new Rng(91);
            for (int r = 0; r < rows; r++)
            {
                p.VGrad(0, r * rh, S, rh, Hex("#f2f2f2"), Hex("#a8a8a8"), -1, 0.25f);
                p.Rect(0, (r + 1) * rh - 2, S, 2, new Color(0, 0, 0, 0.35f), 0.1f);
                for (int y = 0; y < (int)rh; y++) p.Rect(0, r * rh + y, S, 1, new Color(0, 0, 0, 0), 0.3f + 0.6f * y / rh);
                float off = r % 2 == 0 ? 0 : S / 16f;
                for (int c = 0; c < 9; c++)
                {
                    float x = c * S / 8f + off;
                    p.Rect(x - 1, r * rh, 2, rh, new Color(0, 0, 0, 0.25f), 0.2f, -1, true);
                    p.Rect(x + 1, r * rh, S / 8f - 2, rh, new Color(1, 1, 1, rng.Range(-0.05f, 0.08f) + 0.04f), -1, -1, true);
                }
            }
            p.Speckle(0.05f, 92);
            normal = p.BakeNormal("roof-normal", 6f);
            return p.Bake("roof-tiles", aniso: 4);
        }

        /// <summary>Flat-roof membrane with gravel speckle and seams. 1 texture = 8 m.</summary>
        public static TexData FlatRoof()
        {
            const int S = 256;
            var p = new TexPainter(S, S, false, true);
            p.Fill(Hex("#b4b2ac"));
            for (int i = 0; i < p.Smooth.Length; i++) p.Smooth[i] = 0.12f;
            ApplyFractal(p, 4, 0.06f, 101);
            p.Speckle(0.12f, 102);
            for (int k = 0; k < 4; k++) p.Rect(0, k * S / 4f, S, 1.5f, new Color(0.3f, 0.3f, 0.3f, 0.35f), -1, -1, true);
            return p.Bake("flat-roof", aniso: 4);
        }

        /// <summary>Shipping container side ribs (white, tinted by material). 1 texture = 2 m.</summary>
        public static TexData ContainerRibs(out TexData normal)
        {
            const int S = 128;
            var p = new TexPainter(S, S, true, true);
            p.Fill(Color.white);
            for (int x = 0; x < S; x++)
            {
                float t = Mathf.Sin(x / (S / 6f) * Mathf.PI * 2f);
                p.Rect(x, 0, 1, S, t > 0 ? new Color(1, 1, 1, 0) : new Color(0, 0, 0, -t * 0.22f), 0.5f + t * 0.4f, 0.35f);
            }
            p.Rect(0, 0, S, 6, new Color(0, 0, 0, 0.25f), 0.8f);
            p.Rect(0, S - 6, S, 6, new Color(0, 0, 0, 0.25f), 0.8f);
            p.Speckle(0.04f, 111);
            normal = p.BakeNormal("container-normal", 5f);
            return p.Bake("container", aniso: 4);
        }

        /// <summary>Tileable water normal map built from summed waves.</summary>
        public static TexData WaterNormal()
        {
            const int S = 256;
            var p = new TexPainter(S, S, true);
            var rng = new Rng(121);
            var waves = new List<(int kx, int ky, float a, float ph)>();
            for (int i = 0; i < 10; i++) waves.Add((rng.Int(-6, 6), rng.Int(1, 7), rng.Range(0.3f, 1f), rng.Range(0, 6.28f)));
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float h = 0;
                foreach (var w in waves) h += w.a * Mathf.Sin((w.kx * x + w.ky * y) * Mathf.PI * 2f / S + w.ph);
                p.Height[y * S + x] = 0.5f + h * 0.04f;
            }
            return p.BakeNormal("water-normal", 3f);
        }

        /// <summary>Awning stripe atlas: 4 rows (red, green, blue, orange) of coloured/white stripes.</summary>
        public const int AwningRows = 4;

        public static TexData Awnings()
        {
            const int S = 128;
            var p = new TexPainter(S, S, false, true);
            string[] cols = { "#d9443a", "#2e9b57", "#2f6fb7", "#ef9a22" };
            float rh = S / (float)AwningRows;
            for (int r = 0; r < AwningRows; r++)
            {
                for (int k = 0; k < 8; k++) p.Rect(k * S / 8f, r * rh, S / 8f, rh, k % 2 == 0 ? Hex(cols[r]) : Hex("#f7f3ea"), -1, 0.25f);
                p.Rect(0, r * rh + rh - 3, S, 3, new Color(0, 0, 0, 0.2f));
            }
            return p.Bake("awnings", aniso: 2);
        }

        static void ApplyFractal(TexPainter p, int cells, float amount, int seed)
        {
            for (int y = 0; y < p.H; y++)
            for (int x = 0; x < p.W; x++)
            {
                float n = Noise.Fractal(x / (float)p.W, y / (float)p.H, cells, seed) * 2f - 1f;
                int i = y * p.W + x;
                var c = p.Albedo[i];
                float k = 1f + n * amount;
                p.Albedo[i] = new Color(c.r * k, c.g * k, c.b * k, 1f);
            }
        }

        // ------------------------------------------------------------------ signs

        /// <summary>Made-up, kid-friendly shop names for the sign atlas.</summary>
        public static readonly string[] ShopNames =
        {
            "BAKERY", "TOY TOWN", "BOOKS", "PIZZA PALS", "ICE CREAM", "PET PALACE", "FLOWERS", "CAFE",
            "BIKE SHOP", "SWEETS", "MUSIC", "GROCERY", "COMICS", "SHOES", "GAMES", "FRUIT & VEG",
        };

        public const int SignCols = 2;
        public const int SignRows = 8;

        /// <summary>Atlas of shop signs (2 x 8 cells, 8:1 aspect). Returns albedo; the same texture is used as emission.</summary>
        public static TexData ShopSigns()
        {
            const int W = 1024, H = 512;
            var p = new TexPainter(W, H, false, true);
            string[] bgs = { "#c0392b", "#1f6fb2", "#27ae60", "#8e44ad", "#e67e22", "#16a085", "#d35400", "#2c3e50" };
            float cw = W / (float)SignCols, ch = H / (float)SignRows;
            for (int k = 0; k < ShopNames.Length; k++)
            {
                int c = k % SignCols, r = k / SignCols;
                float x = c * cw, y = r * ch;
                p.Rect(x, y, cw, ch, Hex("#f4f1e8"), -1, 0.3f);
                p.Rect(x + 4, y + 4, cw - 8, ch - 8, Hex(bgs[k % bgs.Length]), -1, 0.4f);
                BitmapFont.DrawCentered(p, ShopNames[k], x + 14, y + 10, cw - 28, ch - 20, Hex("#fffbe8"));
            }
            return p.Bake("shop-signs", aniso: 4);
        }

        /// <summary>Station sign: white text on a coloured panel with a border (4:1).</summary>
        public static TexData StationSign(Role role)
        {
            const int W = 512, H = 128;
            var p = new TexPainter(W, H, false, true);
            string label = role == Role.Police ? "POLICE" : role == Role.Fire ? "FIRE STATION" : "HOSPITAL";
            var bg = role == Role.Police ? Hex("#1f4fd1") : role == Role.Fire ? Hex("#c0392b") : Hex("#17a05d");
            p.Fill(Color.white);
            p.Rect(6, 6, W - 12, H - 12, bg, -1, 0.5f);
            if (role == Role.Medic)
            {
                p.Rect(22, 34, 60, 20, Color.white);
                p.Rect(42, 14, 20, 60, Color.white);
                BitmapFont.DrawCentered(p, label, 100, 16, W - 120, H - 32, Color.white);
            }
            else if (role == Role.Police)
            {
                p.Disc(56, H / 2f, 34, Hex("#f1c40f"));
                p.Disc(56, H / 2f, 26, bg);
                p.Disc(56, H / 2f, 10, Hex("#f1c40f"));
                BitmapFont.DrawCentered(p, label, 100, 16, W - 120, H - 32, Color.white);
            }
            else BitmapFont.DrawCentered(p, label, 20, 18, W - 40, H - 36, Color.white);
            return p.Bake($"sign-{role}", aniso: 4);
        }

        /// <summary>Helipad "H" roof marking.</summary>
        public static TexData Helipad()
        {
            const int S = 256;
            var p = new TexPainter(S, S, false, true);
            p.Fill(Hex("#4c5257"));
            p.Disc(S / 2f, S / 2f, S * 0.46f, Hex("#f2f2f2"));
            p.Disc(S / 2f, S / 2f, S * 0.42f, Hex("#4c5257"));
            p.Rect(S * 0.32f, S * 0.27f, S * 0.08f, S * 0.46f, Hex("#f2f2f2"));
            p.Rect(S * 0.60f, S * 0.27f, S * 0.08f, S * 0.46f, Hex("#f2f2f2"));
            p.Rect(S * 0.32f, S * 0.46f, S * 0.36f, S * 0.08f, Hex("#f2f2f2"));
            return p.Bake("helipad", wrap: TextureWrapMode.Clamp);
        }
    }
}
