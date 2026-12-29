using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace RescueCity.EditorTools
{
    /// <summary>
    /// Creates template material assets under Resources/RescueCity/Materials so IL2CPP standalone builds
    /// never strip runtime shaders (URP/Unlit, URP/Particles/Unlit, Skybox/Procedural) or their blend variants.
    /// </summary>
    public static class RuntimeMaterialsBuilder
    {
        public const string Folder = "Assets/RescueCity/Resources/RescueCity/Materials";

        [MenuItem("Rescue City/Rebuild Runtime Material Templates")]
        public static void BuildAll()
        {
            Directory.CreateDirectory(Folder);

            CreateOrUpdate("MarkerTransparent", "Universal Render Pipeline/Unlit", m =>
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_ZWrite", 0f);
                m.SetFloat("_Cull", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                m.renderQueue = (int)RenderQueue.Transparent;
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(1f, 0.8f, 0.2f, 0.35f));
            });

            CreateOrUpdate("HoseLine", "Universal Render Pipeline/Unlit", m =>
            {
                m.SetFloat("_Surface", 0f);
                m.SetFloat("_ZWrite", 1f);
                m.SetOverrideTag("RenderType", "Opaque");
                m.renderQueue = (int)RenderQueue.Geometry;
                m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(0.92f, 0.85f, 0.62f, 1f));
            });

            CreateOrUpdate("ParticleAdditive", "Universal Render Pipeline/Particles/Unlit", m =>
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 2f);
                m.SetFloat("_ZWrite", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)BlendMode.One);
                m.renderQueue = (int)RenderQueue.Transparent;
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            });

            CreateOrUpdate("ParticleAlpha", "Universal Render Pipeline/Particles/Unlit", m =>
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_ZWrite", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                m.renderQueue = (int)RenderQueue.Transparent;
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            });

            CreateOrUpdate("ProceduralSky", "Skybox/Procedural", m =>
            {
                m.SetFloat("_SunSize", 0.035f);
                m.SetFloat("_SunSizeConvergence", 6f);
                m.SetFloat("_AtmosphereThickness", 1f);
                m.SetFloat("_Exposure", 1.15f);
            });

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[RuntimeMaterialsBuilder] Rebuilt template materials in {Folder}");
        }

        static void CreateOrUpdate(string name, string shaderName, System.Action<Material> configure)
        {
            var shader = Shader.Find(shaderName);
            if (!shader)
            {
                Debug.LogError($"[RuntimeMaterialsBuilder] Shader not found: {shaderName}");
                return;
            }
            string path = $"{Folder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }
            configure(mat);
            EditorUtility.SetDirty(mat);
        }
    }
}
