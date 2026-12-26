using System.Collections.Generic;
using UnityEngine;

namespace RescueCity.Vehicles.Visuals
{
    /// <summary>
    /// Shared materials for procedural vehicles, created from URP/Lit templates in Resources/RescueCity/Vehicles
    /// (the template assets keep the emission / alpha-test shader variants in player builds).
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class VehicleMaterials
    {
        public const string ResourceFolder = "RescueCity/Vehicles/";
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int Smoothness = Shader.PropertyToID("_Smoothness");
        static readonly int Metallic = Shader.PropertyToID("_Metallic");
        static readonly int EmissionMap = Shader.PropertyToID("_EmissionMap");
        public static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        static Material _lit, _emissive, _cutout;
        static Material _detail, _chrome, _glass, _lamp;
        static readonly Dictionary<Color32, Material> Paints = new Dictionary<Color32, Material>();
        static readonly Dictionary<string, Material> Decals = new Dictionary<string, Material>();

        static Material Template(ref Material cache, string name, bool emissive, bool cutout)
        {
            if (cache) return cache;
            cache = Resources.Load<Material>(ResourceFolder + name);
            if (!cache)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                cache = new Material(shader) { name = name, hideFlags = HideFlags.DontSave };
                if (emissive)
                {
                    cache.EnableKeyword("_EMISSION");
                    cache.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                }
                if (cutout)
                {
                    cache.EnableKeyword("_ALPHATEST_ON");
                    cache.SetFloat("_AlphaClip", 1);
                    cache.SetFloat("_Cutoff", 0.5f);
                }
            }
            return cache;
        }

        static Material Make(Material template, string name, Color color, float smooth, float metal, Texture tex)
        {
            var m = new Material(template) { name = name, hideFlags = HideFlags.DontSave };
            m.SetTexture(BaseMap, tex);
            m.SetColor(BaseColor, color);
            m.SetFloat(Smoothness, smooth);
            m.SetFloat(Metallic, metal);
            m.enableInstancing = true;
            return m;
        }

        static Material Lit => Template(ref _lit, "VehicleLit", false, false);
        static Material EmissiveTemplate => Template(ref _emissive, "VehicleEmissive", true, false);
        static Material CutoutTemplate => Template(ref _cutout, "VehicleCutout", false, true);

        public static Material Paint(Color c)
        {
            var key = (Color32)c;
            if (Paints.TryGetValue(key, out var m) && m) return m;
            m = Make(Lit, "VehiclePaint_" + ColorUtility.ToHtmlStringRGB(c), c, 0.8f, 0.2f, VehiclePalette.Base);
            Paints[key] = m;
            return m;
        }

        public static Material Detail => _detail ? _detail : _detail = Make(Lit, "VehicleDetail", Color.white, 0.38f, 0f, VehiclePalette.Base);
        public static Material Chrome => _chrome ? _chrome : _chrome = Make(Lit, "VehicleChrome", Color.white, 0.88f, 0.85f, VehiclePalette.Base);
        public static Material Glass => _glass ? _glass : _glass = Make(Lit, "VehicleGlass", Color.white, 0.95f, 0.15f, VehiclePalette.Base);

        /// <summary>Lamp lenses; brightness is driven per renderer through _EmissionColor (MaterialPropertyBlock).</summary>
        public static Material Lamp
        {
            get
            {
                if (_lamp) return _lamp;
                _lamp = Make(EmissiveTemplate, "VehicleLamp", Color.white, 0.9f, 0f, VehiclePalette.Base);
                _lamp.EnableKeyword("_EMISSION");
                _lamp.SetTexture(EmissionMap, VehiclePalette.Glow);
                _lamp.SetColor(EmissionColor, Color.white * LightLevels.Off);
                return _lamp;
            }
        }

        public static Material Decal(string livery)
        {
            if (Decals.TryGetValue(livery, out var m) && m) return m;
            m = Make(CutoutTemplate, "VehicleDecal_" + livery, Color.white, 0.75f, 0f, LiveryTextures.Get(livery));
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_AlphaClip", 1);
            m.SetFloat("_Cutoff", 0.5f);
            Decals[livery] = m;
            return m;
        }

        public static Material ForChannel(int channel, Color paint, string livery)
        {
            switch (channel)
            {
                case MeshKit.Paint: return Paint(paint);
                case MeshKit.Chrome: return Chrome;
                case MeshKit.Glass: return Glass;
                case MeshKit.Lamp: return Lamp;
                case MeshKit.Decal: return Decal(livery ?? "police");
                default: return Detail;
            }
        }
    }

    /// <summary>Emission multipliers for lamp states.</summary>
    public static class LightLevels
    {
        public const float Off = 0.06f;
        public const float Dim = 1.2f;
        public const float On = 5f;
        public const float Siren = 9f;
    }
}
