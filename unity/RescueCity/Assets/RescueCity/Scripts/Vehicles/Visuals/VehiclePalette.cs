using System.Collections.Generic;
using UnityEngine;

namespace RescueCity.Vehicles.Visuals
{
    /// <summary>
    /// Shared colour atlas for procedural vehicles. Each colour is one texel; meshes point their UVs at it.
    /// A second texture with the same layout stores the glow colour used when a lamp is switched on.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class VehiclePalette
    {
        const int Size = 32;
        static Texture2D _base, _glow;
        static readonly Dictionary<(Color32, Color32), int> Index = new Dictionary<(Color32, Color32), int>();
        static bool _dirty;

        public static Texture2D Base { get { Ensure(); Apply(); return _base; } }
        public static Texture2D Glow { get { Ensure(); Apply(); return _glow; } }

        static void Ensure()
        {
            if (_base) return;
            Index.Clear();
            _base = Make("VehiclePalette");
            _glow = Make("VehiclePaletteGlow");
        }

        static Texture2D Make(string name)
        {
            var t = new Texture2D(Size, Size, TextureFormat.RGBA32, false, false)
            {
                name = name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            var px = new Color32[Size * Size];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
            t.SetPixels32(px);
            t.Apply(false);
            return t;
        }

        public static Vector2 Uv(Color color) => Uv(color, Color.black);

        public static Vector2 Uv(Color color, Color glow)
        {
            Ensure();
            var key = ((Color32)color, (Color32)glow);
            if (!Index.TryGetValue(key, out int i))
            {
                i = Index.Count;
                if (i >= Size * Size)
                {
                    Debug.LogWarning("[Vehicles] Palette full; reusing first colour.");
                    i = 0;
                }
                else
                {
                    Index[key] = i;
                    _base.SetPixel(i % Size, i / Size, color);
                    _glow.SetPixel(i % Size, i / Size, glow);
                    _dirty = true;
                }
            }
            return new Vector2((i % Size + 0.5f) / Size, (i / Size + 0.5f) / Size);
        }

        public static void Apply()
        {
            if (!_dirty || !_base) return;
            _dirty = false;
            _base.Apply(false);
            _glow.Apply(false);
        }

        public static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;
        public static Color Grey(float v) => new Color(v, v, v, 1f);
    }
}
