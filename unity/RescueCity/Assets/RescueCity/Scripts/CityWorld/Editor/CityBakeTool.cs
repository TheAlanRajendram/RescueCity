using System.Collections.Generic;
using System.IO;
using System.Linq;
using RescueCity.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RescueCity.CityWorld.EditorTools
{
    /// <summary>
    /// Builds the city into the open scene with all generated meshes, materials and textures saved as assets, static
    /// flags and lightmap UVs set, so it can be lightmapped. At runtime CityWorldInstaller reuses a baked city with the
    /// same seed instead of rebuilding it.
    /// </summary>
    public static class CityBakeTool
    {
        public const string DefaultFolder = "Assets/RescueCity/Dev/City/Baked";

        [MenuItem("Rescue City/City World/Bake City Into Open Scene")]
        static void Menu()
        {
            var root = BakeIntoOpenScene(2026, DefaultFolder, true);
            Selection.activeGameObject = root;
        }

        [MenuItem("Rescue City/City World/Remove Baked City From Open Scene")]
        public static void RemoveFromOpenScene()
        {
            foreach (var v in Object.FindObjectsByType<CityVisuals>(FindObjectsSortMode.None))
                if (v.baked) Object.DestroyImmediate(v.gameObject);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }

        /// <summary>Bakes the city for <paramref name="seed"/> into the active scene; assets go to <paramref name="assetFolder"/>.</summary>
        public static GameObject BakeIntoOpenScene(int seed, string assetFolder, bool lightmapUVs = true)
        {
            RemoveFromOpenScene();
            Used.Clear();
            var res = CityBuilder.Build(CityGen.Generate(seed), null, new CityBuildOptions { readableTextures = true });
            var root = res.root;
            root.name = "City (baked)";
            var vis = res.visuals;
            vis.baked = true;
            vis.ownedMeshes = new List<Mesh>();
            vis.ownedMaterials = new List<Material>();
            vis.ownedTextures = new List<Texture2D>();

            var staticMeshes = new HashSet<Mesh>(root.transform.Find("Static").GetComponentsInChildren<MeshFilter>().Select(m => m.sharedMesh));
            foreach (var sub in new[] { "Textures", "Materials", "Meshes" }) Directory.CreateDirectory(Path.Combine(assetFolder, sub));
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var t in res.textures) Save(t, $"{assetFolder}/Textures/{Safe(t.name)}.asset");
                foreach (var m in res.materials) Save(m, $"{assetFolder}/Materials/{Safe(m.name)}.mat");
                foreach (var m in res.meshes)
                {
                    if (lightmapUVs && staticMeshes.Contains(m)) Unwrapping.GenerateSecondaryUVSet(m);
                    Save(m, $"{assetFolder}/Meshes/{Safe(m.name)}.asset");
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            AssetDatabase.SaveAssets();

            const StaticEditorFlags flags = StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic |
                                            StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic;
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>())
            {
                GameObjectUtility.SetStaticEditorFlags(mr.gameObject, flags);
                mr.receiveGI = ReceiveGI.Lightmaps;
            }
            foreach (var c in root.GetComponentsInChildren<Collider>()) GameObjectUtility.SetStaticEditorFlags(c.gameObject, StaticEditorFlags.NavigationStatic);
            EditorSceneManager.MarkSceneDirty(root.scene);
            Debug.Log($"[CityBakeTool] Baked {res} into '{root.scene.name}', assets in {assetFolder}");
            return root;
        }

        static readonly HashSet<string> Used = new HashSet<string>();

        static void Save(Object o, string path)
        {
            string ext = Path.GetExtension(path), stem = path.Substring(0, path.Length - ext.Length);
            for (int k = 2; Used.Contains(path); k++) path = $"{stem}_{k}{ext}";
            Used.Add(path);
            var existing = AssetDatabase.LoadMainAssetAtPath(path);
            if (existing) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(o, path);
        }

        static string Safe(string name)
        {
            foreach (var ch in Path.GetInvalidFileNameChars()) name = name.Replace(ch, '_');
            return name.Replace('#', '_').Replace(' ', '_');
        }
    }
}
