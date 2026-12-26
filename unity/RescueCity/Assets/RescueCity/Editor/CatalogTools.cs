using System.IO;
using System.Linq;
using RescueCity.Contracts;
using UnityEditor;
using UnityEngine;

namespace RescueCity.EditorTools
{
    public static class CatalogTools
    {
        public const string CatalogPath = "Assets/RescueCity/Resources/RescueCity/PrefabCatalog.asset";

        /// <summary>Creates the catalog if missing and adds an (empty) entry for every CatalogKeys key.</summary>
        [MenuItem("Rescue City/Sync Prefab Catalog Keys")]
        public static PrefabCatalog SyncCatalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<PrefabCatalog>(CatalogPath);
            if (!catalog)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(CatalogPath)!);
                catalog = ScriptableObject.CreateInstance<PrefabCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            foreach (var key in CatalogKeys.All)
                if (catalog.entries.All(e => e.key != key))
                    catalog.entries.Add(new PrefabCatalog.Entry { key = key });
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            return catalog;
        }
    }
}
